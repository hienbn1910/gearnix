using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.AdminOrdersApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// POST /api/admin/orders/{id}/ship: Warehouse staff ship a paid order and its units leave the warehouse (Workflow.md
/// §7.3, §8.5; issue #88).
/// </summary>
public sealed class ShipOrderTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Ship_PaidOrder_BecomesShippedAndItsUnitsLeaveTheWarehouseThroughTheLedger()
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var staffId = Guid.CreateVersion7();
        using var staff = NewStaff(factory, staffId);
        var (warehouse, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], 10), (skus[1], 5));
        await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 1))); // unpaid: must keep its unit
        var paid = await PlacePaidOrderAsync(factory, customer, (skus[0], 3), (skus[1], 2));

        var shipped = await ShipOrderAsync(staff, paid.Id);

        Assert.Equal((paid.Id, "Shipped"), (shipped.Id, shipped.Status));
        Assert.Equal("Shipped", (await GetOrderAsync(customer, paid.Id)).Status);
        Assert.Equal((7, 1), await InventoryApi.StockOfAsync(admin, warehouse, skus[0]));
        Assert.Equal((3, 0), await InventoryApi.StockOfAsync(admin, warehouse, skus[1]));
        Assert.Equal(
            new MovementRow("Shipment", -3, 7, "Order", paid.Id, staffId),
            (await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouse))[0].Row()); // newest first
        Assert.Equal(
            new MovementRow("Shipment", -2, 3, "Order", paid.Id, staffId),
            (await InventoryApi.GetWholeLedgerAsync(admin, skus[1], warehouse))[0].Row());
        Assert.Equal(["Shipped", "Shipped"], await ReadReservationStatusesAsync(postgres.ConnectionString, paid.Id));
    }

    [Theory]
    [InlineData("PendingPayment")]
    [InlineData("Shipped")]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    [InlineData("Expired")]
    public async Task Ship_OrderNotPaid_Returns409InvalidStatusAndChangesNothing(string status)
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var staff = NewStaff(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        // Its reservations are committed, so only the order's status can stop the shipment.
        var order = await PlacePaidOrderAsync(factory, customer, (sku, 2));
        await SetStatusAsync(postgres.ConnectionString, order.Id, status);

        var problem = await ProblemResponse.ReadAsync(await PostShipAsync(staff, order.Id));

        Assert.Equal((HttpStatusCode.Conflict, "invalid_status"), (problem.Status, problem.Code));
        Assert.Equal(status, (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal((5, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        Assert.Equal(["Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, sku, warehouse)).Select(m => m.Type));
    }

    [Fact]
    public async Task Ship_UnknownOrder_Returns404()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = NewStaff(factory);

        var problem = await ProblemResponse.ReadAsync(await PostShipAsync(staff, Guid.CreateVersion7()));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (problem.Status, problem.Code));
    }

    /// <summary>Separation of duties (Workflow.md §3): an Admin adjusts stock, so an Admin may not ship.</summary>
    [Theory]
    [InlineData("Admin")]
    [InlineData("Customer")]
    public async Task Ship_NotWarehouseStaff_Returns403AndChangesNothing(string role)
    {
        await using var factory = NewDemoFactory(postgres);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        using var caller = factory.CreateApiClientAs(customerId, role); // even the order's own customer
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await PlacePaidOrderAsync(factory, customer, (sku, 2));

        var problem = await ProblemResponse.ReadAsync(await PostShipAsync(caller, order.Id));

        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (problem.Status, problem.Code));
        Assert.Equal("Paid", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal((5, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Ship_SignedOut_Returns401()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var anonymous = factory.CreateApiClient();

        var problem = await ProblemResponse.ReadAsync(await PostShipAsync(anonymous, Guid.CreateVersion7()));

        Assert.Equal((HttpStatusCode.Unauthorized, "unauthorized"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task Ship_PaidOrderWithoutCommittedReservations_Returns500AndTheOrderStaysPaid()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var staff = NewStaff(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        // Broken on purpose: only the order says it is paid, its reservation is still Active.
        await SetStatusAsync(postgres.ConnectionString, order.Id, "Paid");

        var problem = await ProblemResponse.ReadAsync(await PostShipAsync(staff, order.Id));

        Assert.Equal((HttpStatusCode.InternalServerError, "internal_error"), (problem.Status, problem.Code));
        Assert.Equal("Paid", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal((5, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    /// <summary>A retry starts clean: the movements of the failed attempt must not be written a second time.</summary>
    [Fact]
    public async Task Ship_DeadlockWhileWritingTheLedger_IsRetriedAndShipsOnce()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(database, "Demo");
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        using var staff = NewStaff(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await PlacePaidOrderAsync(factory, customer, (sku, 2));
        await FailingWrites.DeadlockFirstInsertAsync(database, "stock_movements");

        await ShipOrderAsync(staff, order.Id);

        Assert.Equal((3, 0), await InventoryApi.StockOfAsync(admin, warehouse, sku));
        Assert.Equal(
            ["Shipment", "Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, sku, warehouse)).Select(m => m.Type));
    }
}
