using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;
using static Gearnix.Api.IntegrationTests.Payment.WebhookApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>What a genuine webhook changes (Workflow.md §7.9, issue #84).</summary>
public sealed class PaymentWebhookTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)] // past its deadline, but the expiry job has not reached it: the units are still reserved
    public async Task Webhook_Succeeded_PaysTheOrderAndKeepsItsUnitsReserved(bool overdue)
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], 10), (skus[1], 10));
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 2), (skus[1], 3)));
        var payment = await StartPaymentAsync(customer, order.Id);
        if (overdue)
        {
            await MoveDeadlineIntoThePastAsync(postgres.ConnectionString, order.Id);
        }

        var response = await PostSignedAsync(factory, Body(payment.PaymentId, order.Id, order.Total));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Paid", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(("Succeeded", false), await StatusOfAsync(order.Id));
        Assert.Equal(["Committed", "Committed"], await ReadReservationStatusesAsync(postgres.ConnectionString, order.Id));
        Assert.Equal((10, 2), await InventoryApi.StockOfAsync(admin, warehouse, skus[0]));
        Assert.Equal((10, 3), await InventoryApi.StockOfAsync(admin, warehouse, skus[1]));
        Assert.Equal(["Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouse)).Select(m => m.Type));
    }

    /// <summary>The status of the order's only payment, and whether it still has no provider transaction id.</summary>
    private async Task<(string Status, bool WaitsForProvider)> StatusOfAsync(Guid orderId)
    {
        var payment = Assert.Single(await ReadPaymentsAsync(postgres.ConnectionString, orderId));
        return (payment.Status, payment.WaitsForProvider);
    }
}
