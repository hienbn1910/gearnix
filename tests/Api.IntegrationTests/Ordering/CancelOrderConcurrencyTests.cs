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
        var (warehouse, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 1);
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], 50));
        // Keeps enough units reserved that releasing the other order twice would not fail, only show up in Reserved.
        for (var i = 0; i < 2; i++)
        {
            await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 5)));
        }

        var placed = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 2)));

        var responses = await Task.WhenAll(
            Enumerable.Range(0, Parallel).Select(_ => PostCancelAsync(customer, placed.Id)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var refused = await Task.WhenAll(
            responses.Where(r => r.StatusCode != HttpStatusCode.OK).Select(ProblemResponse.ReadAsync));
        Assert.Equal(Parallel - 1, refused.Count(p => (p.Status, p.Code) == (HttpStatusCode.Conflict, "invalid_status")));
        Assert.Equal((50, 10), await StockOfAsync(admin, warehouse, skus[0]));
    }

    [Fact]
    public async Task Cancel_WhileOtherCustomersCheckOutTheSameSkus_ReservedMatchesThePendingOrders()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], Parallel), (skus[1], Parallel));
        var holders = Enumerable.Range(0, Parallel).Select(_ => NewCustomer(factory)).ToList();
        var buyers = Enumerable.Range(0, Parallel).Select(_ => NewCustomer(factory)).ToList();
        // Every unit is held, so a buyer succeeds only with units a cancellation has just released.
        var held = new List<Guid>();
        foreach (var holder in holders)
        {
            held.Add((await CheckoutAsync(holder, CheckoutBody("Hà Nội", (skus[0], 1), (skus[1], 1)))).Id);
        }

        // The buyers list the SKUs the other way round: locking in request order would deadlock with the release.
        var cancellations = holders.Select((holder, i) => PostCancelAsync(holder, held[i]));
        var checkouts = buyers.Select(b => PostCheckoutAsync(b, CheckoutBody("Hà Nội", (skus[1], 1), (skus[0], 1))));
        var all = await Task.WhenAll(cancellations.Zip(checkouts).SelectMany(pair => new[] { pair.First, pair.Second }));
        var cancelled = all.Where((_, i) => i % 2 == 0).ToList();
        var bought = all.Where((_, i) => i % 2 == 1).ToList();

        Assert.All(cancelled, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.All(bought, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        var pending = bought.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal((Parallel, pending), await StockOfAsync(admin, warehouse, skus[0]));
        Assert.Equal((Parallel, pending), await StockOfAsync(admin, warehouse, skus[1]));
        holders.Concat(buyers).ToList().ForEach(client => client.Dispose());
    }

    private static async Task<(int OnHand, int Reserved)> StockOfAsync(HttpClient admin, Guid warehouseId, Guid sku)
    {
        var item = (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}")).Items
            .Single(i => i.SkuId == sku);
        return (item.OnHand, item.Reserved);
    }
}
