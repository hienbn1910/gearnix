using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// POST /api/orders/{id}/payments: the owner starts a payment for an unpaid order (Workflow.md §7.9; issue #81).
/// </summary>
public sealed class StartPaymentTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Start_OwnPendingOrder_CreatesAPendingPaymentAndReturnsThePaymentPage()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);

        var payment = await StartPaymentAsync(customer, order.Id);

        Assert.Equal($"/mock-payment/{payment.PaymentId}?orderId={order.Id}", payment.PaymentUrl);
        Assert.Equal(
            [new StoredPayment(payment.PaymentId, order.Total, "Pending", WaitsForProvider: true)],
            await ReadPaymentsAsync(postgres.ConnectionString, order.Id));
    }

    [Fact]
    public async Task Start_SecondTimeForTheSameOrder_CreatesAnotherPendingPayment()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);

        var first = await StartPaymentAsync(customer, order.Id);
        var second = await StartPaymentAsync(customer, order.Id);

        var stored = await ReadPaymentsAsync(postgres.ConnectionString, order.Id);
        Assert.Equivalent(new[] { first.PaymentId, second.PaymentId }, stored.Select(p => p.Id), strict: true);
        Assert.All(stored, payment => Assert.Equal("Pending", payment.Status));
    }

    [Fact]
    public async Task Start_AnotherCustomersOrder_Returns404LikeAnUnknownOrderAndCreatesNothing()
    {
        await using var factory = NewDemoFactory(postgres);
        using var owner = NewCustomer(factory);
        using var other = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, owner);

        var notYours = await ProblemResponse.ReadAsync(await PostPaymentAsync(other, order.Id));
        var notThere = await ProblemResponse.ReadAsync(await PostPaymentAsync(other, Guid.CreateVersion7()));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (notYours.Status, notYours.Code));
        Assert.Equal((notThere.Status, notThere.BodyWithoutTraceId), (notYours.Status, notYours.BodyWithoutTraceId));
        Assert.Empty(await ReadPaymentsAsync(postgres.ConnectionString, order.Id));
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("Shipped")]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    [InlineData("Expired")]
    public async Task Start_OrderNoLongerPending_Returns409InvalidStatusAndCreatesNothing(string status)
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        await SetStatusAsync(postgres.ConnectionString, order.Id, status);

        var problem = await ProblemResponse.ReadAsync(await PostPaymentAsync(customer, order.Id));

        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (problem.Status, problem.Code));
        Assert.Empty(await ReadPaymentsAsync(postgres.ConnectionString, order.Id));
    }

    [Fact]
    public async Task Start_PendingOrderPastItsDeadline_Returns409InvalidStatusAndCreatesNothing()
    {
        await using var factory = NewDemoFactory(postgres);
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);
        await MoveDeadlineIntoThePastAsync(postgres.ConnectionString, order.Id);

        var problem = await ProblemResponse.ReadAsync(await PostPaymentAsync(customer, order.Id));

        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (problem.Status, problem.Code));
        Assert.Empty(await ReadPaymentsAsync(postgres.ConnectionString, order.Id));
    }

    [Fact]
    public async Task Start_EnvironmentWithoutGateway_Returns503AndCreatesNothing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString); // the Test environment
        using var customer = NewCustomer(factory);
        var order = await PlaceOrderAsync(factory, customer);

        var problem = await ProblemResponse.ReadAsync(await PostPaymentAsync(customer, order.Id));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "service_unavailable"), (problem.Status, problem.Code));
        Assert.Empty(await ReadPaymentsAsync(postgres.ConnectionString, order.Id));
    }

    [Fact]
    public async Task Start_Anonymous_Returns401()
    {
        await using var factory = NewDemoFactory(postgres);
        using var visitor = factory.CreateApiClient();

        var response = await PostPaymentAsync(visitor, Guid.CreateVersion7());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("WarehouseStaff")]
    [InlineData("Admin")]
    public async Task Start_StaffRole_Returns403(string role)
    {
        await using var factory = NewDemoFactory(postgres);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), role);

        var response = await PostPaymentAsync(staff, Guid.CreateVersion7());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Start_WithoutCsrfHeader_Returns403CsrfHeaderMissing()
    {
        await using var factory = NewDemoFactory(postgres);
        using var client = factory.CreateClient(); // no CSRF header
        client.DefaultRequestHeaders.Add(TestAuthHandler.HeaderName, $"{Guid.CreateVersion7()};Customer");

        var problem = await ProblemResponse.ReadAsync(
            await client.PostAsync($"{OrderUrl(Guid.CreateVersion7())}/payments", content: null, Token));

        Assert.Equal((HttpStatusCode.Forbidden, "csrf_header_missing"), (problem.Status, problem.Code));
    }
}
