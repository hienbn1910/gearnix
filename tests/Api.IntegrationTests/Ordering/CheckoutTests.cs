using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.CartApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// POST /api/orders: one warehouse, current prices, idempotency key, pending-order limit (Workflow.md §7.4–§7.7, §8.1;
/// issue #68). Each test signs in as a new Customer and uses SKUs and warehouses of its own; only the test's own
/// warehouses hold its SKUs, so no other test's warehouse is ever a candidate.
/// </summary>
public sealed class CheckoutTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Checkout_EnoughStock_CreatesPendingOrderReservesStockAndEmptiesThoseCartLines()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var phone = await CreateSkuAsync(admin, product.Id, 1_500_000m);
        var cover = await CreateSkuAsync(admin, product.Id, 250_000m);
        var notOrdered = await CreateSkuAsync(admin, product.Id, 99_000m);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (phone.Id, 5), (cover.Id, 5), (notOrdered.Id, 5));
        await SetItemAsync(customer, phone.Id, 2);
        await SetItemAsync(customer, cover.Id, 1);
        await SetItemAsync(customer, notOrdered.Id, 1);

        var response = await PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (phone.Id, 2), (cover.Id, 1)));
        var order = await ReadOrderAsync(response, HttpStatusCode.Created);

        Assert.Equal($"/api/orders/{order.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(("PendingPayment", 3_250_000m), (order.Status, order.Total));
        Assert.Matches(@"^GN-\d{8}-\d{6,}$", order.OrderNumber);
        Assert.InRange(order.ExpiresAt - order.ServerNow, TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(15));

        var stock = (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouse.Id}")).Items
            .ToDictionary(item => item.SkuId, item => (item.OnHand, item.Reserved));
        Assert.Equal((5, 2), stock[phone.Id]);
        Assert.Equal((5, 1), stock[cover.Id]);
        Assert.Equal((5, 0), stock[notOrdered.Id]);

        // Reserving changes no OnHand, so the ledger still holds only the receipt.
        Assert.Equal(["Receipt"], (await InventoryApi.GetWholeLedgerAsync(admin, phone.Id, warehouse.Id)).Select(m => m.Type));

        Assert.Equal([notOrdered.Id], (await GetCartAsync(customer)).Items.Select(line => line.SkuId));
    }
}
