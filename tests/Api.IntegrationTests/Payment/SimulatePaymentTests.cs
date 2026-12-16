using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// Who may settle which payment, and how often: POST /api/mock-gateway/payments/{id}/simulate (Workflow.md §7.9, issue #81).
/// </summary>
public sealed class SimulatePaymentTests(PostgresFixture postgres)
{
    private static readonly object Success = new { outcome = "Succeeded" };

    private readonly WebhookClock _clock = new();
    private readonly FakeWebhookReceiver _receiver = new();

    [Fact]
    public async Task Simulate_AnotherCustomersPayment_Returns404LikeAnUnknownPaymentAndLeavesItOpen()
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var owner = NewCustomer(factory);
        using var other = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, owner);
        var payment = await StartPaymentAsync(owner, order.Id);

        var notYours = await ProblemResponse.ReadAsync(await PostSimulateAsync(other, payment.PaymentId, Success));
        var notThere = await ProblemResponse.ReadAsync(await PostSimulateAsync(other, Guid.CreateVersion7(), Success));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (notYours.Status, notYours.Code));
        Assert.Equal((notThere.Status, notThere.BodyWithoutTraceId), (notYours.Status, notYours.BodyWithoutTraceId));
        await SimulateAsync(owner, payment.PaymentId, Success); // the attempt did not settle it
    }

    [Fact]
    public async Task Simulate_SettledPayment_Returns409InvalidStatusAndSendsNothingMore()
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);
        await SimulateAsync(customer, payment.PaymentId, new { outcome = "Failed" });
        Assert.Contains("\"Failed\"", (await _receiver.NextAsync()).Body);

        var problem = await ProblemResponse.ReadAsync(await PostSimulateAsync(customer, payment.PaymentId, Success));

        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (problem.Status, problem.Code));
        // The next webhook to arrive belongs to the next payment: nothing was sent in between.
        var retry = await StartPaymentAsync(customer, order.Id);
        await SimulateAsync(customer, retry.PaymentId, Success);
        Assert.Contains(retry.PaymentId.ToString(), (await _receiver.NextAsync()).Body);
    }

    [Fact]
    public async Task Simulate_20TimesInParallel_SettlesOnce()
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => Task.Run(() => PostSimulateAsync(customer, payment.PaymentId, Success), Token)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Accepted);
        Assert.Equal(19, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Contains(payment.PaymentId.ToString(), (await _receiver.NextAsync()).Body);
        await _receiver.ExpectSilenceAsync();
    }

    [Fact]
    public async Task Simulate_MoreThan24HoursAfterTheStart_Returns404()
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var remembered = await StartPaymentAsync(customer, order.Id);
        var forgotten = await StartPaymentAsync(customer, order.Id);

        _clock.Advance(TimeSpan.FromHours(24));
        await SimulateAsync(customer, remembered.PaymentId, Success);
        _clock.Advance(TimeSpan.FromSeconds(1));
        var problem = await ProblemResponse.ReadAsync(await PostSimulateAsync(customer, forgotten.PaymentId, Success));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (problem.Status, problem.Code));
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"outcome":"Refunded"}""")]
    [InlineData("""{"outcome":7}""")]
    [InlineData("""{"outcome":"Succeeded","delaySeconds":-1}""")]
    [InlineData("""{"outcome":"Succeeded","delaySeconds":301}""")]
    public async Task Simulate_InvalidBody_Returns400AndLeavesThePaymentOpen(string body)
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        var payment = await StartPaymentAsync(customer, order.Id);

        var problem = await ProblemResponse.ReadAsync(
            await PostSimulateAsync(customer, payment.PaymentId, System.Text.Json.JsonDocument.Parse(body)));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        await SimulateAsync(customer, payment.PaymentId, Success);
    }

    [Fact]
    public async Task Simulate_EnvironmentWithoutGateway_HasNoSuchRoute()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString); // the Test environment
        using var visitor = factory.CreateApiClient();

        // Signed out: an existing route would answer 401.
        var response = await PostSimulateAsync(visitor, Guid.CreateVersion7(), Success);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Simulate_Anonymous_Returns401()
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var visitor = factory.CreateApiClient();

        var response = await PostSimulateAsync(visitor, Guid.CreateVersion7(), Success);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("WarehouseStaff")]
    [InlineData("Admin")]
    public async Task Simulate_StaffRole_Returns403(string role)
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), role);

        var response = await PostSimulateAsync(staff, Guid.CreateVersion7(), Success);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Simulate_WithoutCsrfHeader_Returns403CsrfHeaderMissing()
    {
        await using var factory = NewDemoFactory(postgres, _clock, _receiver);
        using var client = factory.CreateClient(); // no CSRF header
        client.DefaultRequestHeaders.Add(TestAuthHandler.HeaderName, $"{Guid.CreateVersion7()};Customer");

        var problem = await ProblemResponse.ReadAsync(
            await PostSimulateAsync(client, Guid.CreateVersion7(), Success));

        Assert.Equal((HttpStatusCode.Forbidden, "csrf_header_missing"), (problem.Status, problem.Code));
    }
}
