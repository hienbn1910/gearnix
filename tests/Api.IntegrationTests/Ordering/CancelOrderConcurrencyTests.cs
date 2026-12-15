using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>Cancellations at the same moment as other actions (Rule.md §9; issue #74).</summary>
public sealed class CancelOrderConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 20;

    [Fact]
    public async Task Cancel_SameOrderManyTimesAtOnce_ExactlyOneSucceedsAndUnitsAreReleasedOnce()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 50);
        // Keeps enough units reserved that releasing the other order twice would not fail, only show up in Reserved.
        for (var i = 0; i < 2; i++)
        {
            await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 5)));
        }

        var placed = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));

        var responses = await Task.WhenAll(
            Enumerable.Range(0, Parallel).Select(_ => PostCancelAsync(customer, placed.Id)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var refused = await Task.WhenAll(
            responses.Where(r => r.StatusCode != HttpStatusCode.OK).Select(ProblemResponse.ReadAsync));
        Assert.Equal(Parallel - 1, refused.Count(p => (p.Status, p.Code) == (HttpStatusCode.Conflict, "invalid_status")));
        Assert.Equal((50, 10), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Cancel_WhileOtherCustomersCheckOutTheSameSkus_ReservedMatchesThePendingOrders()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        // The holders take all but `free` units, so at least that many buyers succeed; the rest depend on released units.
        const int free = 5;
        const int onHand = Parallel + free;
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], onHand), (skus[1], onHand));
        var holders = Enumerable.Range(0, Parallel).Select(_ => NewCustomer(factory)).ToList();
        var buyers = Enumerable.Range(0, Parallel).Select(_ => NewCustomer(factory)).ToList();
        var held = new List<Guid>();
        foreach (var holder in holders)
        {
            held.Add((await CheckoutAsync(holder, CheckoutBody("Hà Nội", (skus[0], 1), (skus[1], 1)))).Id);
        }

        // The buyers list the SKUs the other way round; both sides still lock the stock items in SkuId order.
        var cancellations = holders.Select((holder, i) => PostCancelAsync(holder, held[i]));
        var checkouts = buyers.Select(b => PostCheckoutAsync(b, CheckoutBody("Hà Nội", (skus[1], 1), (skus[0], 1))));
        var all = await Task.WhenAll(cancellations.Zip(checkouts).SelectMany(pair => new[] { pair.First, pair.Second }));
        var cancelled = all.Where((_, i) => i % 2 == 0).ToList();
        var bought = all.Where((_, i) => i % 2 == 1).ToList();

        Assert.All(cancelled, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var pending = bought.Count(r => r.StatusCode == HttpStatusCode.Created);
        var refused = await Task.WhenAll(
            bought.Where(r => r.StatusCode != HttpStatusCode.Created).Select(ProblemResponse.ReadAsync));
        Assert.InRange(pending, free, Parallel);
        Assert.All(refused, p => Assert.Equal((HttpStatusCode.Conflict, "out_of_stock"), (p.Status, p.Code)));
        Assert.Equal((onHand, pending), await InventoryApi.StockOfAsync(admin, warehouse, skus[0]));
        Assert.Equal((onHand, pending), await InventoryApi.StockOfAsync(admin, warehouse, skus[1]));
        holders.Concat(buyers).ToList().ForEach(client => client.Dispose());
    }
}
