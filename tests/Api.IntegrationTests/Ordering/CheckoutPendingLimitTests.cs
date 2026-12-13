using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// A customer may hold at most 3 unpaid orders whose payment deadline has not passed (Workflow.md §7.6; issue #68).
/// Each test signs in as a new Customer and uses SKUs and a warehouse of its own.
/// </summary>
public sealed class CheckoutPendingLimitTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Checkout_FourthPendingOrder_Returns409TooManyPendingOrdersAndStoresNothing()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var (warehouse, sku) = await StockAsync(admin);
        for (var i = 0; i < 3; i++)
        {
            await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        }

        var problem = await ProblemResponse.ReadAsync(
            await PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1))));

        Assert.Equal((HttpStatusCode.Conflict, "too_many_pending_orders"), (problem.Status, problem.Code));
        Assert.Equal(3, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.Equal(3, await ReservedAsync(admin, warehouse, sku));
    }

    [Fact]
    public async Task Checkout_RepeatOfAnEarlierCheckoutAtTheLimit_StillReturnsItsOrder()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = CartApi.NewCustomer(factory);
        var (_, sku) = await StockAsync(admin);
        var key = Guid.NewGuid().ToString();
        var body = CheckoutBody("Hà Nội", (sku, 1));
        var first = await CheckoutAsync(customer, body, key);
        await CheckoutAsync(customer, body);
        await CheckoutAsync(customer, body);

        var repeated = await ReadOrderAsync(await PostCheckoutAsync(customer, body, key), HttpStatusCode.OK);

        Assert.Equal(first.Id, repeated.Id);
    }

    [Fact]
    public async Task Checkout_PendingOrderPastItsDeadline_DoesNotCountTowardTheLimit()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = CartApi.NewCustomer(factory);
        var (_, sku) = await StockAsync(admin);
        var overdue = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));
        await CheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));

        // The expiry job (W4-03) does not exist yet, so the deadline is moved into the past directly: the order is still
        // PendingPayment, as it would be in the minute before the job reaches it.
        await MovePaymentDeadlineToThePastAsync(overdue.Id);
        var response = await PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (sku, 1)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private async Task MovePaymentDeadlineToThePastAsync(Guid orderId)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(
            "UPDATE orders SET expires_at = created_at - interval '1 second' WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", orderId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
    }

    private static async Task<(Guid WarehouseId, Guid Sku)> StockAsync(HttpClient admin)
    {
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10));
        return (warehouseId, skus[0]);
    }

    private static async Task<int> ReservedAsync(HttpClient admin, Guid warehouseId, Guid sku) =>
        (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}")).Items
            .Single(item => item.SkuId == sku).Reserved;
}
