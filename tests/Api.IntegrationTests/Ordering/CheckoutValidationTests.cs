using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// POST /api/orders refuses bad input with 400 before reading anything, and is open to signed-in Customers only
/// (Workflow.md §8.1, §9; issue #68).
/// </summary>
public sealed class CheckoutValidationTests(PostgresFixture postgres)
{
    private static readonly Guid AnySku = Guid.CreateVersion7();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-uuid")]
    [InlineData("12345")]
    public async Task Checkout_MissingOrMalformedIdempotencyKey_Returns400WithKeyError(string? keyHeader)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = CartApi.NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(
            await PostWithKeyHeaderAsync(customer, CheckoutBody("Hà Nội", (AnySku, 1)), keyHeader));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty("idempotencyKey", out _), problem.RawBody);
    }

    public static TheoryData<string, object> InvalidBodies()
    {
        var sku = Guid.CreateVersion7();
        var tooMany = Enumerable.Range(0, 21).Select(_ => (Guid.CreateVersion7(), 1)).ToArray();
        return new TheoryData<string, object>
        {
            { "items", CheckoutBody("Hà Nội") },
            { "items", CheckoutBody("Hà Nội", tooMany) },
            { "items[0].quantity", CheckoutBody("Hà Nội", (sku, 0)) },
            { "items[0].quantity", CheckoutBody("Hà Nội", (sku, 6)) },
            { "items", CheckoutBody("Hà Nội", (sku, 1), (sku, 2)) },
            { "items[0]", new { items = new object?[] { null }, shippingName = "A", shippingPhone = "1", shippingAddress = "B", shippingCity = "C" } },
            { "shippingCity", CheckoutBody("   ", (sku, 1)) },
            { "shippingCity", CheckoutBody(new string('a', 101), (sku, 1)) },
            { "shippingName", Body(sku, name: "") },
            { "shippingName", Body(sku, name: new string('a', 101)) },
            { "shippingPhone", Body(sku, phone: " ") },
            { "shippingPhone", Body(sku, phone: new string('1', 21)) },
            { "shippingAddress", Body(sku, address: "") },
            { "shippingAddress", Body(sku, address: new string('a', 201)) },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Checkout_InvalidBody_Returns400WithFieldError(string field, object body)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = CartApi.NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer, body));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty(field, out _), problem.RawBody);
    }

    [Fact]
    public async Task Checkout_EmptyBody_Returns400WithEveryFieldError()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = CartApi.NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer, new { }));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        var errors = problem.Body.GetProperty("errors");
        Assert.All(["items", "shippingName", "shippingPhone", "shippingAddress", "shippingCity"],
            field => Assert.True(errors.TryGetProperty(field, out _), problem.RawBody));
    }

    [Fact]
    public async Task Checkout_TwentyLinesAndLongestShippingDetails_IsNotAValidationError()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = CartApi.NewCustomer(factory);
        var twenty = Enumerable.Range(0, 20).Select(_ => new { skuId = Guid.CreateVersion7(), quantity = 5 });

        var response = await PostCheckoutAsync(customer, new
        {
            items = twenty,
            shippingName = new string('a', 100),
            shippingPhone = new string('1', 20),
            shippingAddress = new string('a', 200),
            shippingCity = new string('a', 100),
        });

        // The SKUs do not exist, so the request gets past validation and fails later, on the SKUs.
        Assert.NotEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Checkout_Anonymous_Returns401()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var visitor = factory.CreateApiClient();

        var response = await PostCheckoutAsync(visitor, CheckoutBody("Hà Nội", (AnySku, 1)));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("WarehouseStaff")]
    [InlineData("Admin")]
    public async Task Checkout_StaffRole_Returns403(string role)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), role);

        var response = await PostCheckoutAsync(staff, CheckoutBody("Hà Nội", (AnySku, 1)));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Checkout_WithoutCsrfHeader_Returns403CsrfHeaderMissing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient(); // no CSRF header
        client.DefaultRequestHeaders.Add(TestAuthHandler.HeaderName, $"{Guid.CreateVersion7()};Customer");

        var problem = await ProblemResponse.ReadAsync(
            await PostCheckoutAsync(client, CheckoutBody("Hà Nội", (AnySku, 1))));

        Assert.Equal((HttpStatusCode.Forbidden, "csrf_header_missing"), (problem.Status, problem.Code));
    }

    private static object Body(Guid sku, string name = "Nguyễn Văn An", string phone = "0901234567",
        string address = "12 Phố Huế") => new
        {
            items = new[] { new { skuId = sku, quantity = 1 } },
            shippingName = name,
            shippingPhone = phone,
            shippingAddress = address,
            shippingCity = "Hà Nội",
        };
}
