using System.Collections.Concurrent;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.Modules.Payment;
using Gearnix.Api.Modules.Payment.Dtos;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// One run of the refund job (Workflow.md §7.9; issue #86). A run acts on every payment in the database, so each test has
/// a database of its own.
/// </summary>
public sealed class RefundPaymentsTests(PostgresFixture postgres)
{
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly FakeGateway _gateway = new();

    [Fact]
    public async Task RefundDue_PaymentArrivedAfterTheOrderExpired_IsRefundedAndTheOrderStaysExpired()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        var payment = await StartPaymentAsync(customer, order.Id);
        _clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(1, await ExpireOverdueAsync(factory));
        await PayAsync(factory, payment.PaymentId, order.Id, order.Total, "LATE-1");
        Assert.Equal(["RefundRequired"], await ReadPaymentStatusesAsync(database, order.Id));

        await RefundDueAsync(factory);

        Assert.Equal(["Refunded"], await ReadPaymentStatusesAsync(database, order.Id));
        Assert.Equal([("LATE-1", order.Total)], _gateway.Refunds);
        Assert.Equal("Expired", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal((5, 0), await InventoryApi.StockOfAsync(admin, warehouse, sku));

        await RefundDueAsync(factory);

        Assert.Single(_gateway.Refunds); // nothing is left to refund
    }

    [Fact]
    public async Task RefundDue_OtherPayments_AreNeverRefunded()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var failed = await StartPaymentAsync(customer, order.Id);
        await PayAsync(factory, failed.PaymentId, order.Id, order.Total, "FAILED-1", "Failed");
        var succeeded = await StartPaymentAsync(customer, order.Id);
        await StartPaymentAsync(customer, order.Id); // stays Pending
        await PayAsync(factory, succeeded.PaymentId, order.Id, order.Total, "PAID-1");

        await RefundDueAsync(factory);

        Assert.Empty(_gateway.Refunds);
        Assert.Equal(["Failed", "Pending", "Succeeded"], (await ReadPaymentStatusesAsync(database, order.Id)).Order());
    }

    [Fact]
    public async Task RefundDue_GatewayFailsForOnePayment_RefundsTheOthersAndTheNextRunTriesItAgain()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var customer = NewCustomer(factory);
        var first = await NewDueRefundAsync(factory, customer, "T-1");
        _clock.Advance(TimeSpan.FromSeconds(1)); // ids sort by creation time, so the failing payment comes first
        var second = await NewDueRefundAsync(factory, customer, "T-2");
        _gateway.Failing = "T-1";

        await RefundDueAsync(factory);

        Assert.Equal(["RefundRequired"], await ReadPaymentStatusesAsync(database, first));
        Assert.Equal(["Refunded"], await ReadPaymentStatusesAsync(database, second));

        _gateway.Failing = null;
        await RefundDueAsync(factory);

        Assert.Equal(["Refunded"], await ReadPaymentStatusesAsync(database, first));
        Assert.Equal(["T-2", "T-1"], _gateway.Refunds.Select(refund => refund.TransactionId));
    }

    [Fact]
    public async Task RefundDue_OnePaymentCannotBeSaved_RefundsTheOthersAndTheNextRunAsksAgainForTheSameTransaction()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var customer = NewCustomer(factory);
        var first = await NewDueRefundAsync(factory, customer, "T-1");
        _clock.Advance(TimeSpan.FromSeconds(1));
        var second = await NewDueRefundAsync(factory, customer, "T-2");
        await FailingUpdates.StartAsync(database, "payments", "OLD.provider_transaction_id = 'T-1'");

        await RefundDueAsync(factory);

        Assert.Equal(["RefundRequired"], await ReadPaymentStatusesAsync(database, first));
        Assert.Equal(["Refunded"], await ReadPaymentStatusesAsync(database, second));

        await FailingUpdates.StopAsync(database);
        await RefundDueAsync(factory);

        Assert.Equal(["Refunded"], await ReadPaymentStatusesAsync(database, first));
        Assert.Equal(["T-1", "T-2", "T-1"], _gateway.Refunds.Select(refund => refund.TransactionId));
    }

    /// <summary>
    /// Two instances may ask the gateway for the same refund, always with the same transaction id, so it can tell.
    /// </summary>
    [Fact]
    public async Task RefundDue_SeveralRunsAtOnce_RefundEveryPaymentUnderItsOwnTransactionId()
    {
        const int payments = 20;
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var customer = NewCustomer(factory);
        var orders = new List<Guid>();
        for (var i = 0; i < payments; i++)
        {
            orders.Add(await NewDueRefundAsync(factory, customer, $"T-{i}"));
        }

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RefundDueAsync(factory)));

        foreach (var order in orders)
        {
            Assert.Equal(["Refunded"], await ReadPaymentStatusesAsync(database, order));
        }

        Assert.Equal(
            Enumerable.Range(0, payments).Select(i => $"T-{i}").Order(),
            _gateway.Refunds.Select(refund => refund.TransactionId).Distinct().Order());
    }

    [Fact]
    public async Task RefundDue_MoreThanOneBatch_RefundsThemAllInOneRun()
    {
        const int payments = 101; // a batch is 100
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        await using (var connection = new NpgsqlConnection(database))
        {
            // Written directly: through the API this would take 101 orders, and no order is needed here.
            await connection.OpenAsync(Token);
            await using var insert = new NpgsqlCommand(
                $"""
                INSERT INTO payments (id, order_id, provider, provider_transaction_id, amount, status, created_at, updated_at)
                SELECT gen_random_uuid(), gen_random_uuid(), 'Mock', 'T-' || n, 1000, 'RefundRequired', now(), now()
                FROM generate_series(1, {payments}) n
                """,
                connection);
            await insert.ExecuteNonQueryAsync(Token);
        }

        await RefundDueAsync(factory);

        Assert.Equal(payments, _gateway.Refunds.Distinct().Count());
        Assert.Equal(payments, _gateway.Refunds.Count);
    }

    [Fact]
    public async Task Job_AMinutePassed_RefundsThroughTheMockGateway()
    {
        var clock = new WebhookClock();
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(
            database,
            "Demo",
            new Dictionary<string, string?> { ["Ordering:ExpiryIntervalSeconds"] = "3600" }, // only the refund job runs
            services => services.AddSingleton<TimeProvider>(clock),
            runPeriodicJobs: true);
        using var customer = NewCustomer(factory);
        var order = await NewDueRefundAsync(factory, customer, "T-1");

        await clock.PassAsync(TimeSpan.FromSeconds(60));

        // The run happens in the background, and no endpoint shows a payment.
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(Token);
        patience.CancelAfter(TimeSpan.FromSeconds(20));
        while ((await ReadPaymentStatusesAsync(database, order)).Single() != "Refunded")
        {
            await Task.Delay(50, patience.Token);
        }
    }

    /// <summary>A payment that succeeded after its order was cancelled; returns the order.</summary>
    private async Task<Guid> NewDueRefundAsync(GearnixApiFactory factory, HttpClient customer, string transactionId)
    {
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);
        await CancelAsync(customer, order.Id);
        await PayAsync(factory, payment.PaymentId, order.Id, order.Total, transactionId);
        return order.Id;
    }

    private async Task PayAsync(
        GearnixApiFactory factory, Guid paymentId, Guid orderId, decimal amount, string transactionId,
        string status = "Succeeded")
    {
        var body = WebhookApi.Body(paymentId, orderId, amount, status, transactionId);
        (await WebhookApi.PostSignedAsync(factory, body, _clock.GetUtcNow())).EnsureSuccessStatusCode();
    }

    /// <summary>One run of the job, without waiting for its schedule.</summary>
    private static async Task RefundDueAsync(GearnixApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RefundService>().RefundDueAsync(Token);
    }

    private GearnixApiFactory NewFactory(string database) => new(database, "Demo", configureServices: services =>
    {
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<IPaymentGateway>(_gateway);
    });

    /// <summary>The external provider: records the refunds it made and can refuse one.</summary>
    private sealed class FakeGateway : IPaymentGateway
    {
        public ConcurrentQueue<(string TransactionId, decimal Amount)> Refunds { get; } = new();

        public string? Failing { get; set; }

        public string OpenPayment(GatewayPayment payment) => "/pay";

        public Task RefundAsync(string providerTransactionId, decimal amount, CancellationToken cancellationToken)
        {
            if (providerTransactionId == Failing)
            {
                throw new HttpRequestException("The gateway is down.");
            }

            Refunds.Enqueue((providerTransactionId, amount));
            return Task.CompletedTask;
        }
    }
}
