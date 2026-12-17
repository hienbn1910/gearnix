using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.Modules.Ordering;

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

    private GearnixApiFactory NewFactory(string database) =>
        new(database, configureServices: services => services.AddSingleton<TimeProvider>(_clock));

    /// <summary>One run of the job, without waiting for its schedule.</summary>
    private static async Task<int> ExpireOverdueAsync(GearnixApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OrderExpiryService>().ExpireOverdueAsync(Token);
    }
}
