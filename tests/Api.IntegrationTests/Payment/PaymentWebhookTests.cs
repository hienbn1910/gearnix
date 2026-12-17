using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.Modules.Payment.MockGateway;

using Microsoft.Extensions.DependencyInjection;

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

    [Fact]
    public async Task Webhook_Failed_LeavesTheOrderPendingAndANewPaymentCanSucceed()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var first = await StartPaymentAsync(customer, order.Id);

        await ReportAsync(factory, Body(first.PaymentId, order.Id, order.Total, "Failed"));

        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(("Failed", false), await StatusOfAsync(order.Id));
        Assert.Equal(["Active"], await ReadReservationStatusesAsync(postgres.ConnectionString, order.Id));

        var second = await StartPaymentAsync(customer, order.Id);
        await ReportAsync(factory, Body(second.PaymentId, order.Id, order.Total));

        Assert.Equal("Paid", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(["Failed", "Succeeded"], await ReadPaymentStatusesAsync(postgres.ConnectionString, order.Id));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task Webhook_WrongAmount_FailsThePaymentAndLeavesTheOrderPending(int difference)
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        await ReportAsync(factory, Body(payment.PaymentId, order.Id, order.Total + difference));

        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(("Failed", false), await StatusOfAsync(order.Id));
        Assert.Equal(["Active"], await ReadReservationStatusesAsync(postgres.ConnectionString, order.Id));
    }

    [Theory]
    [InlineData("Succeeded", "Paid")]
    [InlineData("Failed", "PendingPayment")]
    public async Task Webhook_SentAgain_Returns200AndChangesNothingMore(string outcome, string orderStatus)
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);
        var body = Body(payment.PaymentId, order.Id, order.Total, outcome);
        await ReportAsync(factory, body);

        await ReportAsync(factory, body);

        Assert.Equal(orderStatus, (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal((outcome, false), await StatusOfAsync(order.Id));
    }

    [Fact]
    public async Task Webhook_SettledPaymentWithAnotherTransactionId_Returns400AndChangesNothing()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);
        await ReportAsync(factory, Body(payment.PaymentId, order.Id, order.Total, "Failed"));

        await ReportRefusedAsync(factory, Body(payment.PaymentId, order.Id, order.Total));

        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(("Failed", false), await StatusOfAsync(order.Id));
    }

    [Fact]
    public async Task Webhook_TransactionIdOfAnotherPayment_Returns400AndChangesNothing()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var paid = await PlaceOrderAsync(factory, customer);
        var pending = await PlaceOrderAsync(factory, customer);
        var paidPayment = await StartPaymentAsync(customer, paid.Id);
        var pendingPayment = await StartPaymentAsync(customer, pending.Id);
        var transactionId = $"TEST-{Guid.NewGuid():N}";
        await ReportAsync(factory, Body(paidPayment.PaymentId, paid.Id, paid.Total, transactionId: transactionId));

        await ReportRefusedAsync(
            factory, Body(pendingPayment.PaymentId, pending.Id, pending.Total, transactionId: transactionId));

        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, pending.Id)).Status);
        Assert.Equal(("Pending", true), await StatusOfAsync(pending.Id));
    }

    [Fact]
    public async Task Webhook_TransactionIdTheDatabaseCannotStore_Returns400AndChangesNothing()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        await ReportRefusedAsync(
            factory, Body(payment.PaymentId, order.Id, order.Total, transactionId: "T\0")); // NUL

        Assert.Equal(("Pending", true), await StatusOfAsync(order.Id));
    }

    [Fact]
    public async Task Webhook_UnknownPaymentOrPaymentOfAnotherOrder_Returns400AndChangesNothing()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var other = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        await ReportRefusedAsync(factory, Body(Guid.CreateVersion7(), order.Id, order.Total));
        await ReportRefusedAsync(factory, Body(payment.PaymentId, other.Id, order.Total));

        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, other.Id)).Status);
        Assert.Equal(("Pending", true), await StatusOfAsync(order.Id));
    }

    [Fact]
    public async Task Webhook_SucceededForACancelledOrder_RequiresARefundAndLeavesOrderAndStockAlone()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        var payment = await StartPaymentAsync(customer, order.Id);
        await CancelAsync(customer, order.Id);

        await ReportAsync(factory, Body(payment.PaymentId, order.Id, order.Total));

        Assert.Equal("Cancelled", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(("RefundRequired", false), await StatusOfAsync(order.Id));
        Assert.Equal(["Released"], await ReadReservationStatusesAsync(postgres.ConnectionString, order.Id));
        Assert.Equal((5, 0), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Theory]
    [InlineData("Expired")] // set directly: the expiry job would act on the whole shared database
    [InlineData("Shipped")] // no shipment yet (W4-04)
    [InlineData("Completed")]
    public async Task Webhook_SucceededForAnOrderNoLongerPending_RequiresARefund(string status)
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        var payment = await StartPaymentAsync(customer, order.Id);
        await SetStatusAsync(postgres.ConnectionString, order.Id, status);

        await ReportAsync(factory, Body(payment.PaymentId, order.Id, order.Total));

        Assert.Equal(status, (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(("RefundRequired", false), await StatusOfAsync(order.Id));
        Assert.Equal(["Active"], await ReadReservationStatusesAsync(postgres.ConnectionString, order.Id)); // only the status was set
        Assert.Equal((5, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Webhook_SecondPaymentForAPaidOrder_RequiresARefundOfTheSecondOnly()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        var first = await StartPaymentAsync(customer, order.Id);
        var second = await StartPaymentAsync(customer, order.Id);
        await ReportAsync(factory, Body(first.PaymentId, order.Id, order.Total));

        await ReportAsync(factory, Body(second.PaymentId, order.Id, order.Total));

        Assert.Equal("Paid", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(["Succeeded", "RefundRequired"], await ReadPaymentStatusesAsync(postgres.ConnectionString, order.Id));
        Assert.Equal(["Committed"], await ReadReservationStatusesAsync(postgres.ConnectionString, order.Id));
        Assert.Equal((5, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    /// <summary>The mock gateway and the endpoint agree on the signature and the body: nothing is faked in between.</summary>
    [Fact]
    public async Task MockGateway_PaymentSimulatedAsSucceeded_PaysTheOrder()
    {
        GearnixApiFactory? shop = null;
        await using var factory = NewDemoFactory(postgres, services =>
            services.AddHttpClient(MockWebhookSender.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => shop!.Server.CreateHandler())); // set before the first webhook
        shop = factory;
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        await SimulateAsync(customer, payment.PaymentId, new { outcome = "Succeeded", duplicate = true });

        // Polls like the storefront: the webhook is sent in the background.
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(20));
        while ((await GetOrderAsync(customer, order.Id)).Status != "Paid")
        {
            await Task.Delay(50, patience.Token);
        }

        Assert.Equal(("Succeeded", false), await StatusOfAsync(order.Id));
    }

    /// <summary>Sends a genuine webhook and expects the shop to accept it (200, no body).</summary>
    private static async Task ReportAsync(GearnixApiFactory factory, string body)
    {
        var response = await PostSignedAsync(factory, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>Sends a signed webhook that the shop cannot apply, and expects 400.</summary>
    private static async Task ReportRefusedAsync(GearnixApiFactory factory, string body)
    {
        var problem = await ProblemResponse.ReadAsync(await PostSignedAsync(factory, body));
        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
    }

    /// <summary>The status of the order's only payment, and whether it still has no provider transaction id.</summary>
    private async Task<(string Status, bool WaitsForProvider)> StatusOfAsync(Guid orderId)
    {
        var payment = Assert.Single(await ReadPaymentsAsync(postgres.ConnectionString, orderId));
        return (payment.Status, payment.WaitsForProvider);
    }
}
