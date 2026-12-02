using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.Common.Security;
using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// POST /api/admin/stock/adjustments (Workflow.md §7.10; issue #45). Stock is set up through goods receipts
/// (CLAUDE.md invariant 10), each test with its own warehouse and SKUs.
/// </summary>
public sealed class AdminStockAdjustmentsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Adjust_Positive_Returns201AndWritesOneAdjustmentMovement()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        var adminId = Guid.CreateVersion7();
        using var admin = factory.CreateApiClientAs(adminId, "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));

        var response = await InventoryApi.PostAdjustmentAsync(admin, skus[0], warehouseId, 3, "  Found in stock count  ");
        var body = await response.Content.ReadFromJsonAsync<AdjustmentBody>(Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal((skus[0], warehouseId, 3, 8, "Found in stock count"),
            (body.SkuId, body.WarehouseId, body.QuantityDelta, body.OnHandAfter, body.Reason));
        var movements = await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouseId); // newest first
        Assert.Equal(2, movements.Count);
        Assert.Equal(new MovementRow("Adjustment", 3, 8, null, null, adminId), movements[0].Row());
        Assert.Equal((body.MovementId, "Found in stock count"), (movements[0].Id, movements[0].Reason));
        Assert.Empty(await Ledger.FindLedgerMismatchesAsync([warehouseId]));
    }

    [Fact]
    public async Task Adjust_NegativeWithinStock_Returns201AndWritesOneAdjustmentMovement()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        var adminId = Guid.CreateVersion7();
        using var admin = factory.CreateApiClientAs(adminId, "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));

        var body = await ReadCreatedAsync(await InventoryApi.PostAdjustmentAsync(admin, skus[0], warehouseId, -2, "Damaged"));

        Assert.Equal((-2, 3), (body.QuantityDelta, body.OnHandAfter));
        Assert.Equal(3, await Ledger.ReadOnHandAsync(skus[0], warehouseId));
        var movements = await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouseId); // newest first
        Assert.Equal(2, movements.Count);
        Assert.Equal(new MovementRow("Adjustment", -2, 3, null, null, adminId), movements[0].Row());
        Assert.Equal((body.MovementId, "Damaged"), (movements[0].Id, movements[0].Reason));
        Assert.Empty(await Ledger.FindLedgerMismatchesAsync([warehouseId]));
    }

    [Fact]
    public async Task Adjust_BelowZeroWithNothingReserved_Returns409AndRecordsNothing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));

        var problem = await ProblemResponse.ReadAsync(await InventoryApi.PostAdjustmentAsync(admin, skus[0], warehouseId, -6));

        Assert.Equal((HttpStatusCode.Conflict, "adjustment_below_reserved"), (problem.Status, problem.Code));
        Assert.Equal(5, await Ledger.ReadOnHandAsync(skus[0], warehouseId));
        Assert.Single(await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouseId)); // only the receipt
    }

    [Fact]
    public async Task Adjust_BelowReserved_Returns409ButDownToReservedSucceeds()
    {
        // A database of its own: Reserved is set directly, which the shared database must never see.
        var connectionString = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(connectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));
        var ledger = new StockLedger(connectionString);
        await ledger.SetReservedAsync(skus[0], warehouseId, 3); // 3 units held for orders, 2 available

        var tooMuch = await ProblemResponse.ReadAsync(await InventoryApi.PostAdjustmentAsync(admin, skus[0], warehouseId, -3));
        var downToReserved = await ReadCreatedAsync(await InventoryApi.PostAdjustmentAsync(admin, skus[0], warehouseId, -2));

        Assert.Equal((HttpStatusCode.Conflict, "adjustment_below_reserved"), (tooMuch.Status, tooMuch.Code));
        Assert.Equal(3, downToReserved.OnHandAfter);
        Assert.Equal(3, await ledger.ReadOnHandAsync(skus[0], warehouseId));
        Assert.Empty(await ledger.FindLedgerMismatchesAsync([warehouseId]));
    }

    [Fact]
    public async Task Adjust_NoStockItemForTheSkuAndWarehouse_Returns400StockItemNotFound()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5)); // only the first SKU has stock here

        var neverReceived = await ProblemResponse.ReadAsync(
            await InventoryApi.PostAdjustmentAsync(admin, skus[1], warehouseId, 2, "Found in stock count"));
        var unknownSku = await ProblemResponse.ReadAsync(
            await InventoryApi.PostAdjustmentAsync(admin, Guid.CreateVersion7(), warehouseId, 2));
        var unknownWarehouse = await ProblemResponse.ReadAsync(
            await InventoryApi.PostAdjustmentAsync(admin, skus[0], Guid.CreateVersion7(), 2));

        Assert.All([neverReceived, unknownSku, unknownWarehouse], problem =>
            Assert.Equal((HttpStatusCode.BadRequest, "stock_item_not_found"), (problem.Status, problem.Code)));
        Assert.Null(await Ledger.ReadOnHandAsync(skus[1], warehouseId)); // an adjustment never creates a stock item
    }

    [Theory]
    [InlineData(0, "Stock count", "quantityDelta")]
    [InlineData(10_001, "Stock count", "quantityDelta")]
    [InlineData(-10_001, "Stock count", "quantityDelta")]
    [InlineData(-1, "ab", "reason")]
    [InlineData(-1, "     ", "reason")]
    public async Task Adjust_InvalidField_Returns400ValidationFailedOnThatField(int quantityDelta, string reason, string field)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        var problem = await ProblemResponse.ReadAsync(await InventoryApi.PostAdjustmentAsync(
            admin, Guid.CreateVersion7(), Guid.CreateVersion7(), quantityDelta, reason));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty(field, out _), problem.RawBody);
    }

    [Fact]
    public async Task Adjust_ReasonOver500Characters_Returns400ValidationFailedOnReason()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        var problem = await ProblemResponse.ReadAsync(await InventoryApi.PostAdjustmentAsync(
            admin, Guid.CreateVersion7(), Guid.CreateVersion7(), -1, new string('x', 501)));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty("reason", out _), problem.RawBody);
    }

    [Fact]
    public async Task Adjust_InactiveWarehouseAndInactiveSku_Returns201()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var sku = await CreateSkuAsync(admin, product.Id, 1_000_000m, isActive: false);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (sku.Id, 5));
        var deactivate = await admin.PutAsJsonAsync($"/api/admin/warehouses/{warehouse.Id}",
            new { name = warehouse.Name, city = warehouse.City, isActive = false }, Token);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        var body = await ReadCreatedAsync(await InventoryApi.PostAdjustmentAsync(admin, sku.Id, warehouse.Id, -5, "Emptied"));

        Assert.Equal(0, body.OnHandAfter);
    }

    [Theory]
    [InlineData("WarehouseStaff")] // separation of duties: the person who ships must not correct the numbers
    [InlineData("Customer")]
    public async Task Adjust_NotAdmin_Returns403AndChangesNothing(string role)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var client = factory.CreateApiClientAs(Guid.CreateVersion7(), role);
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));

        var response = await InventoryApi.PostAdjustmentAsync(client, skus[0], warehouseId, -1);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(5, await Ledger.ReadOnHandAsync(skus[0], warehouseId));
    }

    [Fact]
    public async Task Adjust_Anonymous_Returns401()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var anonymous = factory.CreateApiClient();

        var response = await InventoryApi.PostAdjustmentAsync(anonymous, Guid.CreateVersion7(), Guid.CreateVersion7(), -1);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Adjust_WithoutCsrfHeader_Returns403CsrfHeaderMissing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        admin.DefaultRequestHeaders.Remove(CsrfHeaderMiddleware.HeaderName);

        var problem = await ProblemResponse.ReadAsync(
            await InventoryApi.PostAdjustmentAsync(admin, Guid.CreateVersion7(), Guid.CreateVersion7(), -1));

        Assert.Equal((HttpStatusCode.Forbidden, "csrf_header_missing"), (problem.Status, problem.Code));
    }

    private StockLedger Ledger => new(postgres.ConnectionString);

    private static async Task<AdjustmentBody> ReadCreatedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<AdjustmentBody>(Token)
            ?? throw new InvalidOperationException("Empty adjustment body.");
    }
}
