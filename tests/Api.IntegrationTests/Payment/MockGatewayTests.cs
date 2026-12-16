using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// The mock gateway (Workflow.md §7.9; issue #81): the customer chooses an outcome and the gateway reports it to the
/// shop's webhook. The receiver is a fake, because the real endpoint comes in W4-02.
/// </summary>
public sealed class MockGatewayTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData("Succeeded")]
    [InlineData("Failed")]
    public async Task Simulate_OwnPayment_SendsOneSignedWebhook(string outcome)
    {
        var clock = new WebhookClock();
        var receiver = new FakeWebhookReceiver();
        await using var factory = NewDemoFactory(postgres, clock, receiver);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        await SimulateAsync(customer, payment.PaymentId, new { outcome });

        var webhook = await receiver.NextAsync();
        Assert.Equal((HttpMethod.Post, GearnixApiFactory.WebhookUrl, "application/json"),
            (webhook.Method, webhook.Url.ToString(), webhook.ContentType));
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), webhook.Timestamp);
        Assert.Equal(SignatureOf(webhook), webhook.Signature);
        var body = JsonDocument.Parse(webhook.Body).RootElement;
        Assert.Equal(["paymentId", "providerTransactionId", "orderId", "amount", "status"], PropertyNames(body));
        Assert.Equal(payment.PaymentId, body.GetProperty("paymentId").GetGuid());
        Assert.NotEmpty(body.GetProperty("providerTransactionId").GetString()!); // Assert fails on null as well
        Assert.Equal(order.Id, body.GetProperty("orderId").GetGuid());
        Assert.Equal(order.Total, body.GetProperty("amount").GetDecimal());
        Assert.Equal(outcome, body.GetProperty("status").GetString());
        Assert.False(receiver.HasMore);
    }

    /// <summary>The signature as Workflow.md §7.9 defines it: HMAC-SHA256 of "{timestamp}.{rawBody}".</summary>
    private static string SignatureOf(ReceivedWebhook webhook) => Convert.ToHexStringLower(HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(GearnixApiFactory.WebhookSecret),
        Encoding.UTF8.GetBytes($"{webhook.Timestamp}.{webhook.Body}")));
}
