using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// POST /api/orders/{id}/cancel: the owner cancels an unpaid order and its units become available again (Workflow.md
/// §7.3, §8.6; issue #74). Each test uses customers, SKUs and a warehouse of its own.
/// </summary>
public sealed class CancelOrderTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Cancel_PendingOrder_BecomesCancelledAndReleasesItsUnits()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var other = NewCustomer(factory);
        var (warehouse, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], 10), (skus[1], 10));
        await CheckoutAsync(other, CheckoutBody("Hà Nội", (skus[0], 1))); // must keep its unit
        var placed = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 2), (skus[1], 3)));
        await SetItemAsync(customer, skus[0], 4);
        var before = await GetOrderAsync(customer, placed.Id);
        Assert.Equal([(10, 3), (10, 3)], await StockAsync(admin, warehouse, skus));

        var cancelled = await CancelAsync(customer, placed.Id);

        Assert.Equal((placed.Id, "Cancelled"), (cancelled.Id, cancelled.Status));
        Assert.True(cancelled.ServerNow >= before.ServerNow);
        Assert.Equal(before.Lines, cancelled.Lines);
        Assert.Equivalent(before with { Status = "Cancelled", ServerNow = cancelled.ServerNow }, cancelled, strict: true);
        Assert.Equal("Cancelled", (await GetOrderAsync(customer, placed.Id)).Status);

        Assert.Equal([(10, 1), (10, 0)], await StockAsync(admin, warehouse, skus));
        // OnHand never moved, so the ledger still holds only the receipt (ADR 0002).
        Assert.Equal(["Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouse)).Select(m => m.Type));
        Assert.Equal([(skus[0], 4)], (await GetCartAsync(customer)).Items.Select(line => (line.SkuId, line.Quantity)));
    }

    [Fact]
    public async Task Cancel_AnotherCustomersOrder_Returns404LikeAnUnknownOrderAndChangesNothing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var owner = NewCustomer(factory);
        using var other = NewCustomer(factory);
        var (warehouse, sku) = await StockedSkuAsync(admin, units: 5);
        var placed = await CheckoutAsync(owner, CheckoutBody("Hà Nội", (sku, 2)));

        var notYours = await ProblemResponse.ReadAsync(await PostCancelAsync(other, placed.Id));
        var notThere = await ProblemResponse.ReadAsync(await PostCancelAsync(other, Guid.CreateVersion7()));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (notYours.Status, notYours.Code));
        Assert.Equal((notThere.Status, notThere.BodyWithoutTraceId), (notYours.Status, notYours.BodyWithoutTraceId));
        Assert.Equal("PendingPayment", (await GetOrderAsync(owner, placed.Id)).Status);
        Assert.Equal([(5, 2)], await StockAsync(admin, warehouse, [sku]));
    }

    [Fact]
    public async Task Cancel_MalformedId_Returns404NotFound()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(
            await customer.PostAsync($"{OrdersUrl}/not-a-guid/cancel", content: null, Token));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task Cancel_AlreadyCancelledOrder_Returns409InvalidStatusAndReleasesNothingMore()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await StockedSkuAsync(admin, units: 10);
        await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 3))); // its units must stay reserved
        var placed = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        await CancelAsync(customer, placed.Id);

        var problem = await ProblemResponse.ReadAsync(await PostCancelAsync(customer, placed.Id));

        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (problem.Status, problem.Code));
        Assert.Equal([(10, 3)], await StockAsync(admin, warehouse, [sku]));
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("Shipped")]
    [InlineData("Completed")]
    [InlineData("Expired")]
    public async Task Cancel_OrderNoLongerPending_Returns409InvalidStatusAndChangesNothing(string status)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await StockedSkuAsync(admin, units: 5);
        var placed = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        await SetStatusAsync(postgres.ConnectionString, placed.Id, status);

        var problem = await ProblemResponse.ReadAsync(await PostCancelAsync(customer, placed.Id));

        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (problem.Status, problem.Code));
        Assert.Equal(status, (await GetOrderAsync(customer, placed.Id)).Status);
        Assert.Equal([(5, 2)], await StockAsync(admin, warehouse, [sku]));
    }

    /// <summary>A new SKU with <paramref name="units"/> on hand in a new warehouse.</summary>
    private static async Task<(Guid WarehouseId, Guid Sku)> StockedSkuAsync(HttpClient admin, int units)
    {
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], units));
        return (warehouseId, skus[0]);
    }

    /// <summary>OnHand and Reserved of each SKU in the warehouse, in the order of <paramref name="skus"/>.</summary>
    private static async Task<List<(int OnHand, int Reserved)>> StockAsync(
        HttpClient admin, Guid warehouseId, IEnumerable<Guid> skus)
    {
        var items = (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}")).Items
            .ToDictionary(item => item.SkuId, item => (item.OnHand, item.Reserved));
        return skus.Select(sku => items[sku]).ToList();
    }
}
