using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// Checkouts at the same moment (Rule.md §9): C1 and C2 of Workflow.md §13.3 at full size (issue #77), and the
/// pending-order limit (issue #68). Requests reach the API in memory and the database pool holds 50 connections, so the
/// 1,000-user run over a real network is a load test (W4-07).
/// </summary>
public sealed class CheckoutConcurrencyTests(PostgresFixture postgres)
{
    /// <summary>C1: the core promise. One unit, 200 customers, and it is sold once.</summary>
    [Fact]
    public async Task Checkout_ManyCustomersForTheLastUnit_ExactlyOneGetsIt()
    {
        const int buyers = 200;
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 1);
        var customers = Enumerable.Range(0, buyers).Select(_ => CartApi.NewCustomer(factory)).ToList();

        var responses = await Task.WhenAll(
            customers.Select(customer => PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)))));
        var codes = await Task.WhenAll(responses.Select(async r => (r.StatusCode, (await ProblemResponse.ReadAsync(r)).Code)));

        Assert.Equal(1, codes.Count(c => c.StatusCode == HttpStatusCode.Created));
        Assert.Equal(buyers - 1, codes.Count(c => c == (HttpStatusCode.Conflict, "out_of_stock")));
        Assert.Equal((1, 1), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        customers.ForEach(c => c.Dispose());
    }

    /// <summary>C2: one checkout repeated 50 times, as a client does when it gets no answer, is one order.</summary>
    [Fact]
    public async Task Checkout_SameKeyManyTimesAtOnce_CreatesExactlyOneOrderAndEveryResponseNamesIt()
    {
        const int repeats = 50;
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 2 * repeats); // enough for every repeat to be an order
        var key = Guid.NewGuid().ToString();
        var body = CheckoutBody("Hà Nội", (sku, 2));

        var responses = await Task.WhenAll(Enumerable.Range(0, repeats).Select(_ => PostCheckoutAsync(customer, body, key)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(repeats - 1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var orders = await Task.WhenAll(responses.Select(r => ReadOrderAsync(r, r.StatusCode)));
        Assert.Single(orders.Select(o => o.Id).Distinct());
        Assert.Equal(1, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.Equal((2 * repeats, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Checkout_ManyDifferentKeysAtOnceWithTwoPendingOrders_ExactlyOneMoreSucceeds()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 50);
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
        Assert.Equal((50, 3), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }
}
