using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Identity.AccountsApi;
using static Gearnix.Api.IntegrationTests.Ordering.AdminOrdersApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>GET /api/admin/orders/{id}: what staff need to pack and send an order (Workflow.md §9; issue #88; ADR 0011).</summary>
public sealed class AdminOrderDetailTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Get_AnyCustomersOrder_ShowsLinesShippingWarehouseAndTheTimeOfEachStatusChange()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var factory = NewDemoFactory(postgres, services => services.AddSingleton<TimeProvider>(clock));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var staff = NewStaff(factory);
        using var customer = factory.CreateApiClientAs(await RegisterAccountAsync(factory, "Trần Thị Bình"), "Customer");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 10));
        var order = await PlacePaidOrderAsync(factory, customer, (skus[0], 2), (skus[1], 1));
        clock.Advance(TimeSpan.FromMinutes(1));
        var shippedAt = (await ShipOrderAsync(staff, order.Id)).UpdatedAt;
        clock.Advance(TimeSpan.FromMinutes(1));
        var completedAt = (await CompleteOrderAsync(staff, order.Id)).UpdatedAt;

        var detail = await GetStaffOrderAsync(staff, order.Id);

        var own = await GetOrderAsync(customer, order.Id);
        Assert.Equal(
            (order.Id, order.OrderNumber, "Completed", "Trần Thị Bình"),
            (detail.Id, detail.OrderNumber, detail.Status, detail.CustomerName));
        Assert.Equal(
            (warehouseId, (await InventoryApi.GetWarehouseAsync(admin, warehouseId)).Code),
            (detail.WarehouseId, detail.WarehouseCode));
        Assert.Equal(
            ("Nguyễn Văn An", "0901234567", "12 Phố Huế, Hai Bà Trưng", "Hà Nội"),
            (detail.ShippingName, detail.ShippingPhone, detail.ShippingAddress, detail.ShippingCity));
        Assert.Equal((3_000_000m, 3_000_000m), (detail.Subtotal, detail.Total));
        Assert.Equal(2, detail.Lines.Count);
        Assert.Equal(own.Lines, detail.Lines);
        Assert.Equal((own.CreatedAt, own.ExpiresAt), (detail.CreatedAt, detail.ExpiresAt));
        Assert.Equal(
            (own.CreatedAt, shippedAt, completedAt), // paid at once: the clock had not moved
            (detail.PaidAt, detail.ShippedAt, detail.CompletedAt));
        Assert.Equal((own.CreatedAt.AddMinutes(1), own.CreatedAt.AddMinutes(2)), (shippedAt, completedAt));
        Assert.Equal((null, null), (detail.CancelledAt, detail.ExpiredAt));
        Assert.Equivalent(detail, await GetStaffOrderAsync(admin, order.Id), strict: true); // Admins may read too
    }

    [Fact]
    public async Task Get_CancelledOrderOfSomeoneWithoutAnAccount_ShowsWhenItWasCancelledAndNoName()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        await CancelAsync(customer, order.Id);

        var detail = await GetStaffOrderAsync(admin, order.Id);

        Assert.Equal(("Cancelled", null), (detail.Status, detail.CustomerName));
        Assert.Equal(await ReadCancelledAtAsync(postgres.ConnectionString, order.Id), detail.CancelledAt);
        Assert.Equal((null, null, null), (detail.PaidAt, detail.ShippedAt, detail.CompletedAt));
    }

    [Fact]
    public async Task Get_ExpiredOrder_ShowsWhenItExpired()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token); // the expiry job acts on the whole database
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var factory = new GearnixApiFactory(
            database, configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        clock.Advance(TimeSpan.FromHours(1));
        await ExpireOverdueAsync(factory);

        var detail = await GetStaffOrderAsync(admin, order.Id);

        Assert.Equal("Expired", detail.Status);
        Assert.Equal(detail.CreatedAt.AddHours(1), detail.ExpiredAt);
        Assert.Null(detail.CancelledAt);
    }

    [Fact]
    public async Task Get_UnknownOrder_Returns404()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = NewStaff(factory);

        var problem = await ProblemResponse.ReadAsync(
            await staff.GetAsync($"{AdminOrdersUrl}/{Guid.CreateVersion7()}", Token));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (problem.Status, problem.Code));
    }

    [Fact]
    public async Task Get_Customer_Returns403EvenForTheirOwnOrder()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));

        var problem = await ProblemResponse.ReadAsync(await customer.GetAsync($"{AdminOrdersUrl}/{order.Id}", Token));

        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"), (problem.Status, problem.Code));
    }
}
