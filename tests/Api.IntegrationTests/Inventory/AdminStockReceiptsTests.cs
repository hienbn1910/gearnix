using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.Common.Security;
using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// POST /api/admin/stock/receipts (Workflow.md §7.10, §8.4; issue #42). Each test uses its own warehouse and SKUs, so
/// the shared database never mixes their stock.
/// </summary>
public sealed class AdminStockReceiptsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Receive_OneLine_Returns201WithReceiptIdAndOnHandAfter()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 1);

        var response = await InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[0], 7));
        var body = await response.Content.ReadFromJsonAsync<ReceiptBody>(Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.ReceiptId);
        Assert.Equal(warehouseId, body.WarehouseId);
        Assert.Equal([new ReceiptLineBody(skus[0], 7, 7)], body.Lines);
    }

    [Fact]
    public async Task Receive_SecondReceipt_AddsOnTopOfTheFirst()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 1);

        var first = await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 3));
        var second = await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 7));

        Assert.Equal(3, first.Lines.Single().OnHandAfter);
        Assert.Equal(10, second.Lines.Single().OnHandAfter);
        Assert.NotEqual(first.ReceiptId, second.ReceiptId);
        Assert.Equal(10, await Ledger.ReadOnHandAsync(skus[0], warehouseId));
    }

    [Fact]
    public async Task Receive_SeveralLines_WritesOneReceiptMovementPerLineWithTheReceiptIdAndActor()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        var actorId = Guid.CreateVersion7();
        using var staff = factory.CreateApiClientAs(actorId, "WarehouseStaff");
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 3);
        await InventoryApi.ReceiveAsync(staff, warehouseId, (skus[1], 4)); // an earlier receipt for one of the SKUs

        var receipt = await InventoryApi.ReceiveAsync(staff, warehouseId, (skus[0], 2), (skus[1], 5), (skus[2], 9));

        Assert.Equal(
            [(skus[0], 2, 2), (skus[1], 5, 9), (skus[2], 9, 9)],
            receipt.Lines.OrderBy(line => skus.IndexOf(line.SkuId)).Select(l => (l.SkuId, l.Quantity, l.OnHandAfter)));
        foreach (var (skuId, quantity, onHandAfter) in new[] { (skus[0], 2, 2), (skus[1], 5, 9), (skus[2], 9, 9) })
        {
            var newest = (await InventoryApi.GetWholeLedgerAsync(admin, skuId, warehouseId))[0];
            Assert.Equal(new MovementRow("Receipt", quantity, onHandAfter, "GoodsReceipt", receipt.ReceiptId, actorId), newest.Row());
        }

        var movementCounts = await Task.WhenAll(skus.Select(async s => (await InventoryApi.GetWholeLedgerAsync(admin, s, warehouseId)).Count));
        Assert.Equal(new[] { 1, 2, 1 }, movementCounts);
        Assert.Empty(await Ledger.FindLedgerMismatchesAsync([warehouseId]));
    }

    [Fact]
    public async Task Receive_SameSkuTwiceInOneReceipt_Returns400ValidationFailedOnLines()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 1);

        var problem = await ProblemResponse.ReadAsync(
            await InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[0], 1), (skus[0], 2)));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty("lines", out _), problem.RawBody);
        Assert.Null(await Ledger.ReadOnHandAsync(skus[0], warehouseId));
    }

    [Fact]
    public async Task Receive_QuantityOutOfRange_Returns400WithTheLineInTheErrorKey()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 2);

        var problem = await ProblemResponse.ReadAsync(
            await InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[0], 1), (skus[1], 10_001)));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty("lines[1].quantity", out _), problem.RawBody);
    }

    [Theory]
    [InlineData(0, 1)] // no lines
    [InlineData(101, 1)] // too many lines
    [InlineData(1, 0)] // quantity 0
    public async Task Receive_LineCountOrQuantityOutOfRange_Returns400ValidationFailed(int lineCount, int quantity)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        // Random SKU ids are enough: validation rejects the request before any SKU is looked at.
        var lines = Enumerable.Range(0, lineCount).Select(_ => (Guid.CreateVersion7(), quantity)).ToArray();

        var problem = await ProblemResponse.ReadAsync(await InventoryApi.PostReceiptAsync(admin, warehouse.Id, lines));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task Receive_UnknownWarehouse_Returns400WarehouseNotFound()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (_, skus) = await NewStockAsync(admin, skuCount: 1);

        var problem = await ProblemResponse.ReadAsync(
            await InventoryApi.PostReceiptAsync(admin, Guid.CreateVersion7(), (skus[0], 1)));

        Assert.Equal((HttpStatusCode.BadRequest, "warehouse_not_found"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task Receive_UnknownSkuAmongValidLines_Returns400SkuNotFoundAndRecordsNothing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[1], 4));
        // Guid v7 ids grow over time, so the unknown SKU sorts after the real ones: the valid lines run first, then
        // the whole receipt must still be undone.
        var unknownSku = Guid.CreateVersion7();

        var problem = await ProblemResponse.ReadAsync(
            await InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[0], 5), (skus[1], 6), (unknownSku, 1)));

        Assert.Equal((HttpStatusCode.BadRequest, "sku_not_found"), (problem.Status, problem.Code));
        Assert.Null(await Ledger.ReadOnHandAsync(skus[0], warehouseId));
        Assert.Equal(4, await Ledger.ReadOnHandAsync(skus[1], warehouseId));
        Assert.Single(await InventoryApi.GetWholeLedgerAsync(admin, skus[1], warehouseId));
        Assert.Empty(await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouseId));
    }

    [Fact]
    public async Task Receive_InactiveWarehouseAndInactiveSku_Returns201()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin, isActive: false);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var inactiveSku = await CreateSkuAsync(admin, product.Id, 1_000_000m, isActive: false);

        var receipt = await InventoryApi.ReceiveAsync(admin, warehouse.Id, (inactiveSku.Id, 3));

        Assert.Equal(3, receipt.Lines.Single().OnHandAfter);
    }

    [Fact]
    public async Task Receive_Customer_Returns403AndAnonymous_Returns401()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = factory.CreateApiClientAs(Guid.CreateVersion7(), "Customer");
        using var anonymous = factory.CreateApiClient();
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 1);

        var asCustomer = await InventoryApi.PostReceiptAsync(customer, warehouseId, (skus[0], 1));
        var asAnonymous = await InventoryApi.PostReceiptAsync(anonymous, warehouseId, (skus[0], 1));

        Assert.Equal(HttpStatusCode.Forbidden, asCustomer.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, asAnonymous.StatusCode);
        Assert.Null(await Ledger.ReadOnHandAsync(skus[0], warehouseId));
    }

    [Fact]
    public async Task Receive_WithoutCsrfHeader_Returns403CsrfHeaderMissing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await NewStockAsync(admin, skuCount: 1);
        admin.DefaultRequestHeaders.Remove(CsrfHeaderMiddleware.HeaderName);

        var problem = await ProblemResponse.ReadAsync(await InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[0], 1)));

        Assert.Equal((HttpStatusCode.Forbidden, "csrf_header_missing"), (problem.Status, problem.Code));
    }

    private StockLedger Ledger => new(postgres.ConnectionString);

    /// <summary>A new warehouse and <paramref name="skuCount"/> new SKUs, created through the admin API.</summary>
    internal static async Task<(Guid WarehouseId, List<Guid> Skus)> NewStockAsync(HttpClient admin, int skuCount)
    {
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var skus = new List<Guid>();
        for (var i = 0; i < skuCount; i++)
        {
            skus.Add((await CreateSkuAsync(admin, product.Id, 1_000_000m)).Id);
        }

        return (warehouse.Id, skus);
    }
}
