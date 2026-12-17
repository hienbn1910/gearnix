using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.IntegrationTests.Payment;

using Microsoft.Extensions.DependencyInjection;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>The expiry job as the application runs it: on its schedule, in an environment without the mock gateway.</summary>
public sealed class OrderExpiryJobTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Job_ConfiguredIntervalPassed_ExpiresOverdueOrders()
    {
        var clock = new WebhookClock();
        await using var factory = new GearnixApiFactory(
            await postgres.CreateFreshDatabaseAsync(Token),
            settings: new Dictionary<string, string?>
            {
                ["Ordering:PaymentTimeoutMinutes"] = "1",
                ["Ordering:ExpiryIntervalSeconds"] = "90",
            },
            configureServices: services => services.AddSingleton<TimeProvider>(clock),
            runPeriodicJobs: true);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var (_, sku) = await InventoryApi.NewStockedSkuAsync(admin, units: 5);
        var order = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 2)));

        await clock.PassAsync(TimeSpan.FromSeconds(90));

        // The run happens in the background, so this polls like the storefront.
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(Token);
        patience.CancelAfter(TimeSpan.FromSeconds(20));
        while ((await GetOrderAsync(customer, order.Id)).Status != "Expired")
        {
            await Task.Delay(50, patience.Token);
        }
    }
}
