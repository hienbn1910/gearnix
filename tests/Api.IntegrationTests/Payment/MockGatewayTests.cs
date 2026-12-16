using System.Globalization;
using System.Net;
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
        Assert.Equal(UnixNow(clock), webhook.Timestamp);
        Assert.Equal(SignatureOf(webhook), webhook.Signature);
        var body = JsonDocument.Parse(webhook.Body).RootElement;
        Assert.Equal(["paymentId", "providerTransactionId", "orderId", "amount", "status"], PropertyNames(body));
        Assert.Equal(payment.PaymentId, body.GetProperty("paymentId").GetGuid());
        Assert.NotEmpty(body.GetProperty("providerTransactionId").GetString()!); // Assert fails on null as well
        Assert.Equal(order.Id, body.GetProperty("orderId").GetGuid());
        Assert.Equal(order.Total, body.GetProperty("amount").GetDecimal());
        Assert.Equal(outcome, body.GetProperty("status").GetString());
        await receiver.ExpectSilenceAsync();
    }

    [Fact]
    public async Task Simulate_Duplicate_SendsTheSameWebhookTwice()
    {
        var receiver = new FakeWebhookReceiver();
        await using var factory = NewDemoFactory(postgres, new WebhookClock(), receiver);
        using var customer = NewCustomer(factory);
        var payment = await NewPaymentAsync(factory, customer);

        await SimulateAsync(customer, payment, new { outcome = "Succeeded", duplicate = true });

        var first = await receiver.NextAsync();
        var second = await receiver.NextAsync();
        Assert.Equal(first.Body, second.Body); // including the providerTransactionId
        await receiver.ExpectSilenceAsync();
    }

    [Fact]
    public async Task Simulate_Delayed_SendsTheWebhookLaterAndDoesNotHoldUpOthers()
    {
        var clock = new WebhookClock();
        var receiver = new FakeWebhookReceiver();
        await using var factory = NewDemoFactory(postgres, clock, receiver);
        using var customer = NewCustomer(factory);
        var delayed = await NewPaymentAsync(factory, customer);
        var prompt = await NewPaymentAsync(factory, customer);

        await SimulateAsync(customer, delayed, new { outcome = "Succeeded", delaySeconds = 90 });
        await clock.WaitForTimerAsync(TimeSpan.FromSeconds(90));
        await SimulateAsync(customer, prompt, new { outcome = "Succeeded" });

        Assert.Contains(prompt.ToString(), (await receiver.NextAsync()).Body);
        await receiver.ExpectSilenceAsync();
        clock.Advance(TimeSpan.FromSeconds(90));
        var late = await receiver.NextAsync();
        Assert.Contains(delayed.ToString(), late.Body);
        Assert.Equal(UnixNow(clock), late.Timestamp); // the time of sending, not of settling
    }

    [Fact]
    public async Task Simulate_ManyWebhooksWaiting_DoesNotHoldUpOthers()
    {
        var receiver = new FakeWebhookReceiver();
        await using var factory = NewDemoFactory(postgres, new WebhookClock(), receiver);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        for (var i = 0; i < 60; i++) // 120 waiting webhooks
        {
            var waiting = await StartPaymentAsync(customer, order.Id);
            await SimulateAsync(
                customer, waiting.PaymentId, new { outcome = "Succeeded", duplicate = true, delaySeconds = 300 });
        }

        var prompt = await StartPaymentAsync(customer, order.Id);
        await SimulateAsync(customer, prompt.PaymentId, new { outcome = "Succeeded" });

        Assert.Contains(prompt.PaymentId.ToString(), (await receiver.NextAsync()).Body);
    }

    [Fact]
    public async Task Simulate_WebhookNeverAccepted_IsRetriedAfter1And5And25SecondsThenGivenUp()
    {
        var clock = new WebhookClock();
        var receiver = new FakeWebhookReceiver { Answer = (_, _) => Task.FromResult(HttpStatusCode.NotFound) };
        await using var factory = NewDemoFactory(postgres, clock, receiver);
        using var customer = NewCustomer(factory);
        var payment = await NewPaymentAsync(factory, customer);

        await SimulateAsync(customer, payment, new { outcome = "Succeeded" });

        var attempts = new List<ReceivedWebhook> { await receiver.NextAsync() };
        foreach (var seconds in new[] { 1, 5, 25 })
        {
            await clock.PassAsync(TimeSpan.FromSeconds(seconds));
            var attempt = await receiver.NextAsync();
            Assert.Equal(UnixNow(clock), attempt.Timestamp); // signed again, so a late attempt is not "too old"
            Assert.Equal(SignatureOf(attempt), attempt.Signature);
            attempts.Add(attempt);
        }

        Assert.Single(attempts.Select(attempt => attempt.Body).Distinct());

        // Given up, however much time passes.
        await receiver.ExpectSilenceAsync(); // also gives a wrong extra retry time to start waiting
        clock.Advance(TimeSpan.FromHours(1));
        await receiver.ExpectSilenceAsync();
    }

    [Fact]
    public async Task Simulate_WebhookAcceptedOnTheSecondAttempt_IsNotSentAgain()
    {
        var clock = new WebhookClock();
        var answers = new Queue<HttpStatusCode>([HttpStatusCode.InternalServerError, HttpStatusCode.OK]);
        var receiver = new FakeWebhookReceiver { Answer = (_, _) => Task.FromResult(answers.Dequeue()) };
        await using var factory = NewDemoFactory(postgres, clock, receiver);
        using var customer = NewCustomer(factory);
        var payment = await NewPaymentAsync(factory, customer);

        await SimulateAsync(customer, payment, new { outcome = "Succeeded" });
        await receiver.NextAsync();
        await clock.PassAsync(TimeSpan.FromSeconds(1));
        await receiver.NextAsync();

        await receiver.ExpectSilenceAsync(); // also gives a wrong extra retry time to start waiting
        clock.Advance(TimeSpan.FromHours(1));
        await receiver.ExpectSilenceAsync();
    }

    [Fact]
    public async Task Simulate_ReceiverUnreachableThenSilent_IsRetried()
    {
        var clock = new WebhookClock();
        var attempt = 0;
        var receiver = new FakeWebhookReceiver
        {
            Answer = async (_, cancellationToken) =>
            {
                switch (++attempt)
                {
                    case 1:
                        throw new HttpRequestException("Connection refused");
                    case 2:
                        await Task.Delay(Timeout.Infinite, cancellationToken); // never answers
                        break;
                }

                return HttpStatusCode.OK;
            },
        };
        await using var factory = NewDemoFactory(postgres, clock, receiver);
        using var customer = NewCustomer(factory);
        var payment = await NewPaymentAsync(factory, customer);

        await SimulateAsync(customer, payment, new { outcome = "Succeeded" });

        await receiver.NextAsync();
        await clock.PassAsync(TimeSpan.FromSeconds(1));
        await receiver.NextAsync();
        clock.Advance(TimeSpan.FromSeconds(10)); // the timeout of one attempt
        await clock.PassAsync(TimeSpan.FromSeconds(5));
        Assert.Contains(payment.ToString(), (await receiver.NextAsync()).Body);
    }

    private static string UnixNow(WebhookClock clock) =>
        clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    /// <summary>The signature as Workflow.md §7.9 defines it: HMAC-SHA256 of "{timestamp}.{rawBody}".</summary>
    private static string SignatureOf(ReceivedWebhook webhook) => Convert.ToHexStringLower(HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(GearnixApiFactory.WebhookSecret),
        Encoding.UTF8.GetBytes($"{webhook.Timestamp}.{webhook.Body}")));
}
