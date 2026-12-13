using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// Checkouts at the same moment (Rule.md §9; issue #68, seam 2). Small versions of C1 and C2; the full-size runs are
/// W3-06.
/// </summary>
public sealed class CheckoutConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 20;

    [Fact]
    public async Task Checkout_ManyCustomersForTheLastUnit_ExactlyOneGetsIt()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, sku) = await StockAsync(admin, units: 1);
        var customers = Enumerable.Range(0, Parallel).Select(_ => CartApi.NewCustomer(factory)).ToList();

        var responses = await Task.WhenAll(
            customers.Select(customer => PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)))));
        var codes = await Task.WhenAll(responses.Select(async r => (r.StatusCode, (await ProblemResponse.ReadAsync(r)).Code)));

        Assert.Equal(1, codes.Count(c => c.StatusCode == HttpStatusCode.Created));
        Assert.Equal(Parallel - 1, codes.Count(c => c == (HttpStatusCode.Conflict, "out_of_stock")));
        Assert.Equal((1, 1), await StockOfAsync(admin, warehouse, sku));
        customers.ForEach(c => c.Dispose());
    }

    [Fact]
    public async Task Checkout_SameKeyManyTimesAtOnce_CreatesExactlyOneOrderAndEveryResponseNamesIt()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var (warehouse, sku) = await StockAsync(admin, units: 10);
        var key = Guid.NewGuid().ToString();
        var body = CheckoutBody("Hà Nội", (sku, 2));

        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ => PostCheckoutAsync(customer, body, key)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(Parallel - 1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var orders = await Task.WhenAll(responses.Select(r => ReadOrderAsync(r, r.StatusCode)));
        Assert.Single(orders.Select(o => o.Id).Distinct());
        Assert.Equal(1, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.Equal((10, 2), await StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Checkout_ManyDifferentKeysAtOnceWithTwoPendingOrders_ExactlyOneMoreSucceeds()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var (warehouse, sku) = await StockAsync(admin, units: 50);
        await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));

        // Each request counts 2 pending orders if it counts before the others insert; only one may add the 3rd.
        const int attempts = 10;
        var responses = await Task.WhenAll(Enumerable.Range(0, attempts)
            .Select(_ => PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)))));
        var codes = await Task.WhenAll(responses.Select(async r => (r.StatusCode, (await ProblemResponse.ReadAsync(r)).Code)));

        Assert.Equal(1, codes.Count(c => c.StatusCode == HttpStatusCode.Created));
        Assert.Equal(attempts - 1, codes.Count(c => c == (HttpStatusCode.Conflict, "too_many_pending_orders")));
        Assert.Equal(3, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.Equal((50, 3), await StockOfAsync(admin, warehouse, sku));
    }

    private static async Task<(Guid WarehouseId, Guid Sku)> StockAsync(HttpClient admin, int units)
    {
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], units));
        return (warehouseId, skus[0]);
    }

    private static async Task<(int OnHand, int Reserved)> StockOfAsync(HttpClient admin, Guid warehouseId, Guid sku)
    {
        var item = (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}")).Items
            .Single(i => i.SkuId == sku);
        return (item.OnHand, item.Reserved);
    }
}
