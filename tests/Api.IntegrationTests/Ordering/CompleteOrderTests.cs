using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Ordering.AdminOrdersApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// POST /api/admin/orders/{id}/complete: Warehouse staff complete a shipped order (simulated delivery, Workflow.md §7.3;
/// issue #88).
/// </summary>
public sealed class CompleteOrderTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Complete_ShippedOrder_BecomesCompletedAndStockDoesNotChange()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var staff = NewStaff(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await PlacePaidOrderAsync(factory, customer, (sku, 2));
        await ShipOrderAsync(staff, order.Id);

        var completed = await CompleteOrderAsync(staff, order.Id);

        Assert.Equal((order.Id, "Completed"), (completed.Id, completed.Status));
        Assert.Equal("Completed", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal((3, 0), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        Assert.Equal(
            ["Shipment", "Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, sku, warehouse)).Select(m => m.Type));
    }

    [Theory]
    [InlineData("PendingPayment")]
    [InlineData("Paid")]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    [InlineData("Expired")]
    public async Task Complete_OrderNotShipped_Returns409InvalidStatusAndChangesNothing(string status)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var staff = NewStaff(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        await SetStatusAsync(postgres.ConnectionString, order.Id, status);

        var problem = await ProblemResponse.ReadAsync(await PostCompleteAsync(staff, order.Id));

        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (problem.Status, problem.Code));
        Assert.Equal(status, (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal((5, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Complete_SameOrderManyTimesAtOnce_ExactlyOneSucceeds()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var staff = NewStaff(factory);
        var (_, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await PlacePaidOrderAsync(factory, customer, (sku, 2));
        await ShipOrderAsync(staff, order.Id);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PostCompleteAsync(staff, order.Id)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(19, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Complete_UnknownOrder_Returns404()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = NewStaff(factory);

        var problem = await ProblemResponse.ReadAsync(await PostCompleteAsync(staff, Guid.CreateVersion7()));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (problem.Status, problem.Code));
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Customer")]
    public async Task Complete_NotWarehouseStaff_Returns403(string role)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var caller = factory.CreateApiClientAs(Guid.CreateVersion7(), role);

        var problem = await ProblemResponse.ReadAsync(await PostCompleteAsync(caller, Guid.CreateVersion7()));

        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (problem.Status, problem.Code));
    }
}
