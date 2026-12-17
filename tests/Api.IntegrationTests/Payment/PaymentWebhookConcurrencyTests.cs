using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;
using static Gearnix.Api.IntegrationTests.Payment.WebhookApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>Webhooks at the same moment as each other or as a cancellation (Workflow.md §13.3, Rule.md §9; issue #84).</summary>
public sealed class PaymentWebhookConcurrencyTests(PostgresFixture postgres)
{
    /// <summary>C3: a gateway that sends one webhook ten times at once pays the order once.</summary>
    [Fact]
    public async Task Webhook_SameWebhookManyTimesAtOnce_AllReturn200AndTheOrderIsPaidOnce()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        var payment = await StartPaymentAsync(customer, order.Id);
        var body = Body(payment.PaymentId, order.Id, order.Total);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostSignedAsync(factory, body)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal("Paid", (await GetOrderAsync(customer, order.Id)).Status);
        // A second handling would find the order already paid and ask for a refund.
        Assert.Equal(["Succeeded"], await ReadPaymentStatusesAsync(postgres.ConnectionString, order.Id));
        Assert.Equal(["Committed"], await ReadReservationStatusesAsync(postgres.ConnectionString, order.Id));
        Assert.Equal((5, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Webhook_WhileTheCustomersCancel_EachOrderIsEitherPaidOrCancelledAndStockMatches()
    {
        const int orders = 20;
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: orders);
        var customers = Enumerable.Range(0, orders).Select(_ => NewCustomer(factory)).ToList();
        var placed = new List<(Guid OrderId, string Webhook)>();
        foreach (var customer in customers)
        {
            var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
            var payment = await StartPaymentAsync(customer, order.Id);
            placed.Add((order.Id, Body(payment.PaymentId, order.Id, order.Total)));
        }

        var webhooks = placed.Select(order => PostSignedAsync(factory, order.Webhook));
        var cancellations = customers.Zip(placed, (customer, order) => PostCancelAsync(customer, order.OrderId));
        var all = await Task.WhenAll(webhooks.Zip(cancellations).SelectMany(pair => new[] { pair.First, pair.Second }));

        var paid = 0;
        for (var i = 0; i < orders; i++)
        {
            Assert.Equal(HttpStatusCode.OK, all[2 * i].StatusCode); // the webhook is accepted whoever wins
            var cancelled = all[2 * i + 1].StatusCode == HttpStatusCode.OK;
            var orderId = placed[i].OrderId;
            Assert.Equal(cancelled ? "Cancelled" : "Paid", (await GetOrderAsync(customers[i], orderId)).Status);
            Assert.Equal([cancelled ? "RefundRequired" : "Succeeded"], await ReadPaymentStatusesAsync(postgres.ConnectionString, orderId));
            Assert.Equal(
                [cancelled ? "Released" : "Committed"],
                await ReadReservationStatusesAsync(postgres.ConnectionString, orderId));
            paid += cancelled ? 0 : 1;
        }

        Assert.Equal((orders, paid), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        customers.ForEach(customer => customer.Dispose());
    }

    [Fact]
    public async Task Webhook_TwoPaymentsOfOneOrderSucceedAtOnce_OneCountsAndTheOtherRequiresARefund()
    {
        const int orders = 10;
        await using var factory = NewDemoFactory(postgres);
        var customers = Enumerable.Range(0, orders).Select(_ => NewCustomer(factory)).ToList();
        var orderIds = new List<Guid>();
        var webhooks = new List<string>();
        foreach (var customer in customers)
        {
            var order = await PlaceOrderAsync(factory, customer);
            orderIds.Add(order.Id);
            for (var i = 0; i < 2; i++)
            {
                var payment = await StartPaymentAsync(customer, order.Id);
                webhooks.Add(Body(payment.PaymentId, order.Id, order.Total));
            }
        }

        var responses = await Task.WhenAll(webhooks.Select(webhook => PostSignedAsync(factory, webhook)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        for (var i = 0; i < orders; i++)
        {
            Assert.Equal("Paid", (await GetOrderAsync(customers[i], orderIds[i])).Status);
            Assert.Equal(["RefundRequired", "Succeeded"], (await ReadPaymentStatusesAsync(postgres.ConnectionString, orderIds[i])).Order());
        }

        customers.ForEach(customer => customer.Dispose());
    }
}
