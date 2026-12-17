using System.Globalization;
using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;

using Microsoft.Extensions.DependencyInjection;

using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;
using static Gearnix.Api.IntegrationTests.Payment.WebhookApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// Which webhooks POST /api/payments/webhook believes (Workflow.md §7.9, issue #84): anybody can call it, so without a valid
/// and recent signature nothing may happen.
/// </summary>
public sealed class WebhookVerificationTests(PostgresFixture postgres)
{
    public static TheoryData<string> Forgeries =>
        ["no headers", "no timestamp", "no signature", "empty signature", "other secret", "changed body", "changed time",
            "too old", "too far ahead", "time is not a number", "time out of range"];

    [Theory]
    [MemberData(nameof(Forgeries))]
    public async Task Webhook_NotProvablyRecentAndGenuine_Returns401AndChangesNothing(string forgery)
    {
        var clock = new WebhookClock(); // stands still, so the limit is tested to the second
        await using var factory = NewDemoFactory(postgres, services => services.AddSingleton<TimeProvider>(clock));
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);
        var body = Body(payment.PaymentId, order.Id, order.Total);
        var now = clock.GetUtcNow();
        var timestamp = Unix(now);

        var response = await (forgery switch
        {
            "no headers" => PostAsync(factory, body, null, null),
            "no timestamp" => PostAsync(factory, body, null, Sign("", body)),
            "no signature" => PostAsync(factory, body, timestamp, null),
            "empty signature" => PostAsync(factory, body, timestamp, ""),
            "other secret" => PostAsync(factory, body, timestamp, Sign(timestamp, body, "another-secret-0123456789-0123456789")),
            "changed body" => PostAsync(factory, body + " ", timestamp, Sign(timestamp, body)),
            "changed time" => PostAsync(factory, body, Unix(now.AddSeconds(1)), Sign(timestamp, body)),
            "too old" => PostSignedAsync(factory, body, now.AddSeconds(-301)),
            "too far ahead" => PostSignedAsync(factory, body, now.AddSeconds(301)),
            "time is not a number" => PostAsync(factory, body, "soon", Sign("soon", body)),
            "time out of range" => PostAsync(
                factory, body, "9223372036854775807", Sign("9223372036854775807", body)),
            _ => throw new ArgumentOutOfRangeException(nameof(forgery)),
        });

        var problem = await ProblemResponse.ReadAsync(response);
        var plain = await ProblemResponse.ReadAsync(await PostAsync(factory, body, null, null));
        Assert.Equal((HttpStatusCode.Unauthorized, "unauthorized"), (problem.Status, problem.Code));
        Assert.Equal(plain.BodyWithoutTraceId, problem.BodyWithoutTraceId); // the answer never says what was wrong
        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal("Pending", Assert.Single(await ReadPaymentsAsync(postgres.ConnectionString, order.Id)).Status);
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(300)]
    public async Task Webhook_SignedExactlyFiveMinutesFromNow_IsAccepted(int seconds)
    {
        var clock = new WebhookClock();
        await using var factory = NewDemoFactory(postgres, services => services.AddSingleton<TimeProvider>(clock));
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        var response = await PostSignedAsync(
            factory, Body(payment.PaymentId, order.Id, order.Total), clock.GetUtcNow().AddSeconds(seconds));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"paymentId":"{id}","providerTransactionId":"T1","orderId":"{id}","amount":100}""")] // no status
    [InlineData("""{"paymentId":"{id}","providerTransactionId":"T1","orderId":"{id}","amount":100,"status":0}""")]
    [InlineData("""{"paymentId":"{id}","providerTransactionId":"T1","orderId":"{id}","amount":100,"status":"Refunded"}""")]
    [InlineData("""{"paymentId":"{id}","providerTransactionId":"","orderId":"{id}","amount":100,"status":"Succeeded"}""")]
    [InlineData("""{"paymentId":"{id}","providerTransactionId":null,"orderId":"{id}","amount":100,"status":"Succeeded"}""")]
    public async Task Webhook_SignedButNotAWebhook_Returns400ValidationFailed(string body)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);

        var problem = await ProblemResponse.ReadAsync(
            await PostSignedAsync(factory, body.Replace("{id}", Guid.CreateVersion7().ToString())));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task Webhook_LargerThan16Kilobytes_Returns413()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);

        var response = await PostSignedAsync(factory, new string(' ', 16 * 1024 + 1));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    private static string Unix(DateTimeOffset time) => time.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
}
