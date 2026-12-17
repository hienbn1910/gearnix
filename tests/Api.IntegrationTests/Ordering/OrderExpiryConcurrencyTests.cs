using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.IntegrationTests.Payment;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// The expiry job at the same moment as payments, cancellations and itself (Workflow.md §13.3, Rule.md §9; issue #86).
/// </summary>
public sealed class OrderExpiryConcurrencyTests(PostgresFixture postgres)
{
    private const int Orders = 30;

    /// <summary>C4: each order is paid or expired, never both; money that came too late has to go back.</summary>
    [Fact]
    public async Task ExpireOverdue_WhilePaymentsSucceed_EachOrderIsEitherPaidOrExpiredAndStockMatches()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewDemoFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, Orders);
        var placed = await PlaceOrdersAsync(factory, sku);
        var webhooks = new List<string>();
        foreach (var (customer, order) in placed)
        {
            var paymentId = (await StartPaymentAsync(customer, order.Id)).PaymentId;
            webhooks.Add(WebhookApi.Body(paymentId, order.Id, order.Total));
            await MoveDeadlineIntoThePastAsync(database, order.Id);
        }

        // The run takes the orders from the first to the last and the webhooks come from the last to the first, so they
        // meet somewhere in the middle.
        var run = ExpireOverdueAsync(factory);
        var responses = new List<HttpResponseMessage>();
        foreach (var pair in webhooks.AsEnumerable().Reverse().Chunk(2))
        {
            responses.AddRange(await Task.WhenAll(pair.Select(webhook => WebhookApi.PostSignedAsync(factory, webhook))));
        }

        var expired = await run;

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var paid = 0;
        foreach (var (customer, order) in placed)
        {
            var status = (await GetOrderAsync(customer, order.Id)).Status;
            var payment = Assert.Single(await ReadPaymentStatusesAsync(database, order.Id));
            var reservation = Assert.Single(await ReadReservationStatusesAsync(database, order.Id));
            Assert.Contains(
                (status, payment, reservation),
                new[] { ("Paid", "Succeeded", "Committed"), ("Expired", "RefundRequired", "Released") });
            paid += status == "Paid" ? 1 : 0;
        }

        Assert.Equal(Orders, paid + expired);
        Assert.Equal((Orders, paid), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        placed.ForEach(o => o.Customer.Dispose());
    }

    [Fact]
    public async Task ExpireOverdue_WhileCustomersCancel_EachOrderEndsOnceAndItsUnitsAreReleasedOnce()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewDemoFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, 2 * Orders);
        var placed = await PlaceOrdersAsync(factory, sku);
        // Orders still in time: units released twice would be taken from theirs, instead of failing on Reserved < 0.
        var inTime = await PlaceOrdersAsync(factory, sku);
        foreach (var (_, order) in placed)
        {
            await MoveDeadlineIntoThePastAsync(database, order.Id);
        }

        var run = ExpireOverdueAsync(factory);
        var cancellations = await Task.WhenAll(placed.Select(o => PostCancelAsync(o.Customer, o.Order.Id)));
        var expired = await run;

        for (var i = 0; i < Orders; i++)
        {
            var cancelled = cancellations[i].StatusCode == HttpStatusCode.OK;
            Assert.Equal(
                cancelled ? "Cancelled" : "Expired",
                (await GetOrderAsync(placed[i].Customer, placed[i].Order.Id)).Status);
        }

        Assert.Equal(Orders, expired + cancellations.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal((2 * Orders, Orders), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        placed.Concat(inTime).ToList().ForEach(o => o.Customer.Dispose());
    }

    [Fact]
    public async Task ExpireOverdue_SeveralRunsAtOnce_ExpireEachOrderOnce()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewDemoFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, 2 * Orders);
        var placed = await PlaceOrdersAsync(factory, sku);
        var inTime = await PlaceOrdersAsync(factory, sku); // as above: shows units released twice
        foreach (var (_, order) in placed)
        {
            await MoveDeadlineIntoThePastAsync(database, order.Id);
        }

        var expired = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ExpireOverdueAsync(factory)));

        Assert.Equal(Orders, expired.Sum());
        Assert.Equal((2 * Orders, Orders), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        placed.Concat(inTime).ToList().ForEach(o => o.Customer.Dispose());
    }

    /// <summary>One unpaid order of 1 unit for each of <see cref="Orders"/> customers.</summary>
    private static async Task<List<(HttpClient Customer, OrderCreatedBody Order)>> PlaceOrdersAsync(
        GearnixApiFactory factory, Guid sku)
    {
        var placed = new List<(HttpClient, OrderCreatedBody)>();
        for (var i = 0; i < Orders; i++)
        {
            var customer = NewCustomer(factory);
            placed.Add((customer, await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)))));
        }

        return placed;
    }

    /// <summary>With the mock gateway, so payments can be started.</summary>
    private static GearnixApiFactory NewDemoFactory(string database) => new(database, "Demo");
}
