using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.Modules.Identity;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Identity.AccountsApi;
using static Gearnix.Api.IntegrationTests.Ordering.AdminOrdersApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// GET /api/admin/orders: every customer's orders in one status, for staff (Workflow.md §9; issue #88; ADR 0011). The
/// list covers the whole database, so tests that read its rows have a database of their own.
/// </summary>
public sealed class AdminOrderListTests(PostgresFixture postgres)
{
    [Fact]
    public async Task List_ShowsOrdersOfTheStatusWithCustomerNameWarehouseCodeAndTotals()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(Token); // the roles, to register
        }

        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var staff = NewStaff(factory);
        var customerId = await RegisterAccountAsync(factory, "Trần Thị Bình");
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        using var noAccount = NewCustomer(factory);
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        var warehouse = await InventoryApi.GetWarehouseAsync(admin, warehouseId);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 10));
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 2), (skus[1], 1)));
        var orderWithoutAccount = await CheckoutAsync(noAccount, CheckoutBody("Hà Nội", (skus[0], 1)));
        var paid = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 1)));
        await SetStatusAsync(database, paid.Id, "Paid");

        var page = await ListStaffOrdersAsync(staff, "status=PendingPayment");

        Assert.Equal((1, 20, 2), (page.Page, page.PageSize, page.TotalCount));
        Assert.Equal([orderWithoutAccount.Id, order.Id], page.Items.Select(o => o.Id)); // newest first
        var createdAt = (await GetOrderAsync(customer, order.Id)).CreatedAt;
        Assert.Equal(
            new StaffOrderItemBody(
                order.Id, order.OrderNumber, "PendingPayment", "Trần Thị Bình", warehouse.Code, 2, order.Total, createdAt),
            page.Items[1]);
        Assert.Null(page.Items[0].CustomerName);
        Assert.Equal([paid.Id], (await ListStaffOrdersAsync(admin, "status=Paid")).Items.Select(o => o.Id));
    }

    /// <summary>Paid and Shipped orders wait for staff, so the one waiting longest comes first.</summary>
    [Theory]
    [InlineData("PendingPayment", false)]
    [InlineData("Paid", true)]
    [InlineData("Shipped", true)]
    [InlineData("Completed", false)]
    [InlineData("Cancelled", false)]
    [InlineData("Expired", false)]
    public async Task List_OrdersWaitingForStaffAreOldestFirst_OthersNewestFirst_AcrossPages(
        string status, bool oldestFirst)
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var factory = new GearnixApiFactory(
            database, configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 10);
        var created = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
            await SetStatusAsync(database, order.Id, status);
            created.Add(order.Id);
            clock.Advance(TimeSpan.FromMinutes(1));
        }

        var first = await ListStaffOrdersAsync(admin, $"status={status}&pageSize=2");
        var second = await ListStaffOrdersAsync(admin, $"status={status}&pageSize=2&page=2");

        Assert.Equal(
            oldestFirst ? created : created.AsEnumerable().Reverse(),
            first.Items.Concat(second.Items).Select(o => o.Id));
        Assert.Equal((2, 2, 3), (second.Page, second.PageSize, second.TotalCount));
    }

    [Theory]
    [InlineData("", "status")]
    [InlineData("status=", "status")]
    [InlineData("status=Lost", "status")]
    [InlineData("status=1", "status")] // a number is not a status name
    [InlineData("status=Paid&pageSize=101", "pageSize")]
    public async Task List_InvalidQuery_Returns400KeyedByTheParameter(string query, string expectedKey)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = NewStaff(factory);

        var problem = await ProblemResponse.ReadAsync(await staff.GetAsync($"{AdminOrdersUrl}?{query}", Token));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.Equal([expectedKey], problem.Body.GetProperty("errors").EnumerateObject().Select(error => error.Name));
    }

    [Fact]
    public async Task List_Customer_Returns403()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = NewCustomer(factory);

        var problem = await ProblemResponse.ReadAsync(await customer.GetAsync($"{AdminOrdersUrl}?status=Paid", Token));

        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task List_SignedOut_Returns401()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var anonymous = factory.CreateApiClient();

        var problem = await ProblemResponse.ReadAsync(await anonymous.GetAsync($"{AdminOrdersUrl}?status=Paid", Token));

        Assert.Equal((HttpStatusCode.Unauthorized, "unauthorized"), (problem.Status, problem.Code));
    }
}
