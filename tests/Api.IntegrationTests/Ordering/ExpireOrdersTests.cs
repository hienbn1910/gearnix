using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.IntegrationTests.Payment;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;
using static Gearnix.Api.IntegrationTests.Payment.PaymentApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// One run of the expiry job (Workflow.md §7.8, §8.3; issue #86). A run acts on every order in the database, so each
/// test has a database of its own.
/// </summary>
public sealed class ExpireOrdersTests(PostgresFixture postgres)
{
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    [Fact]
    public async Task ExpireOverdue_OverdueOrder_ExpiresItAndMakesItsUnitsAvailable()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 2);
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], 10), (skus[1], 10));
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 2), (skus[1], 3)));
        _clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));

        var expired = await ExpireOverdueAsync(factory);

        Assert.Equal(1, expired);
        Assert.Equal("Expired", (await GetOrderAsync(customer, order.Id)).Status);
        Assert.Equal(["Released", "Released"], await ReadReservationStatusesAsync(database, order.Id));
        Assert.Equal((10, 0), await InventoryApi.StockOfAsync(admin, warehouse, skus[0]));
        Assert.Equal((10, 0), await InventoryApi.StockOfAsync(admin, warehouse, skus[1]));
        Assert.Equal(["Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouse)).Select(m => m.Type));
    }

    [Fact]
    public async Task ExpireOverdue_OrdersNotOverdueOrNoLongerUnpaid_AreLeftAlone()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewDemoFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 10);
        var paid = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        var payment = await StartPaymentAsync(customer, paid.Id);
        await WebhookApi.PostSignedAsync(factory, WebhookApi.Body(payment.PaymentId, paid.Id, paid.Total), _clock.GetUtcNow());
        var cancelled = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        await CancelAsync(customer, cancelled.Id);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var stillInTime = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 4)));
        _clock.Advance(TimeSpan.FromMinutes(15)); // exactly at the deadline of the last order

        Assert.Equal(0, await ExpireOverdueAsync(factory));

        Assert.Equal("Paid", (await GetOrderAsync(customer, paid.Id)).Status);
        Assert.Equal("Cancelled", (await GetOrderAsync(customer, cancelled.Id)).Status);
        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, stillInTime.Id)).Status);
        Assert.Equal((10, 5), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task ExpireOverdue_MoreThanOneBatch_ExpiresThemAllInOneRun()
    {
        const int orders = 102; // a batch is 100
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: orders);
        for (var i = 0; i < orders / 3; i++)
        {
            using var customer = NewCustomer(factory); // a customer may have 3 unpaid orders
            for (var j = 0; j < 3; j++)
            {
                await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
            }
        }

        _clock.Advance(TimeSpan.FromMinutes(16));

        await FailingUpdates.StartAsync(database, "orders", "true");
        Assert.Equal(0, await ExpireOverdueAsync(factory)); // a whole batch fails, and the run still ends
        await FailingUpdates.StopAsync(database);

        Assert.Equal(orders, await ExpireOverdueAsync(factory));
        Assert.Equal((orders, 0), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task ExpireOverdue_OneOrderFails_TheOthersExpireAndTheNextRunTriesItAgain()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 10);
        var broken = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        var healthy = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));
        await FailingUpdates.StartAsync(database, "orders", $"OLD.id = '{broken.Id}'");
        _clock.Advance(TimeSpan.FromMinutes(16));

        Assert.Equal(1, await ExpireOverdueAsync(factory));

        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, broken.Id)).Status);
        Assert.Equal("Expired", (await GetOrderAsync(customer, healthy.Id)).Status);
        Assert.Equal((10, 1), await InventoryApi.StockOfAsync(admin, warehouse, sku));

        await FailingUpdates.StopAsync(database);

        Assert.Equal(1, await ExpireOverdueAsync(factory));
        Assert.Equal((10, 0), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task ExpireOverdue_DatabaseBecomesUnavailable_EndsTheRunAndTheNextOneContinues()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = NewFactory(database);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (warehouse, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 10);
        var orders = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            orders.Add((await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)))).Id);
            _clock.Advance(TimeSpan.FromSeconds(1)); // ids sort by creation time
        }

        _clock.Advance(TimeSpan.FromMinutes(16));
        await FailingUpdates.StartAsync(database, "orders", $"OLD.id = '{orders[1]}'", "57P01"); // server shutting down

        await Assert.ThrowsAnyAsync<Exception>(() => ExpireOverdueAsync(factory));

        Assert.Equal("Expired", (await GetOrderAsync(customer, orders[0])).Status);
        Assert.Equal("PendingPayment", (await GetOrderAsync(customer, orders[2])).Status); // not even tried
        Assert.Equal((10, 2), await InventoryApi.StockOfAsync(admin, warehouse, sku));

        await FailingUpdates.StopAsync(database);

        Assert.Equal(2, await ExpireOverdueAsync(factory));
        Assert.Equal((10, 0), await InventoryApi.StockOfAsync(admin, warehouse, sku));
    }

    /// <summary>With the mock gateway, so orders can be paid.</summary>
    private GearnixApiFactory NewDemoFactory(string database) =>
        new(database, "Demo", configureServices: services => services.AddSingleton<TimeProvider>(_clock));

    private GearnixApiFactory NewFactory(string database) =>
        new(database, configureServices: services => services.AddSingleton<TimeProvider>(_clock));
}
