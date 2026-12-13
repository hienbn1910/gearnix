using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Ordering.OrdersApi;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// Repeating a checkout with the same Idempotency-Key returns the same order and never a second one (Workflow.md §7.7;
/// issue #68). Each test signs in as a new Customer and uses SKUs and a warehouse of its own.
/// </summary>
public sealed class CheckoutIdempotencyTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Checkout_SameKeyAndSameRequest_Returns200WithTheSameOrderAndReservesOnce()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var (warehouse, skus) = await StockAsync(admin, 2);
        var key = Guid.NewGuid().ToString();
        var body = CheckoutBody("Hà Nội", (skus[0], 2), (skus[1], 1));

        var created = await CheckoutAsync(customer, body, key);
        var repeated = await ReadOrderAsync(await PostCheckoutAsync(customer, body, key), HttpStatusCode.OK);

        Assert.Equal(
            (created.Id, created.OrderNumber, created.Status, created.Total, created.ExpiresAt),
            (repeated.Id, repeated.OrderNumber, repeated.Status, repeated.Total, repeated.ExpiresAt));
        Assert.True(repeated.ServerNow >= created.ServerNow);
        Assert.Equal(1, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.Equal([2, 1], await ReservedAsync(admin, warehouse, skus));
    }

    [Fact]
    public async Task Checkout_SameKeyWithLinesReorderedSpacesAndUpperCaseKey_IsTheSameRequest()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = CartApi.NewCustomer(factory);
        var (_, skus) = await StockAsync(admin, 2);
        var key = Guid.NewGuid().ToString();

        var created = await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 2), (skus[1], 1)), key);
        var repeated = await ReadOrderAsync(
            await PostCheckoutAsync(customer, new
            {
                items = new[] { new { skuId = skus[1], quantity = 1 }, new { skuId = skus[0], quantity = 2 } },
                shippingName = "  Nguyễn Văn An ",
                shippingPhone = "0901234567 ",
                shippingAddress = " 12 Phố Huế, Hai Bà Trưng",
                shippingCity = "Hà Nội  ",
            }, key.ToUpperInvariant()),
            HttpStatusCode.OK);

        Assert.Equal(created.Id, repeated.Id);
    }

    [Fact]
    public async Task Checkout_SameKeyAndDifferentRequest_Returns409IdempotencyKeyReused()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var customerId = Guid.CreateVersion7();
        using var customer = factory.CreateApiClientAs(customerId, "Customer");
        var (warehouse, skus) = await StockAsync(admin, 1);
        var key = Guid.NewGuid().ToString();
        await CheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 1)), key);

        var problems = new[]
        {
            await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer, CheckoutBody("Hà Nội", (skus[0], 2)), key)),
            await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer, CheckoutBody("Đà Nẵng", (skus[0], 1)), key)),
        };

        Assert.All(problems,
            p => Assert.Equal((HttpStatusCode.Conflict, "idempotency_key_reused"), (p.Status, p.Code)));
        Assert.Equal(1, await CountOrdersAsync(postgres.ConnectionString, customerId));
        Assert.Equal([1], await ReservedAsync(admin, warehouse, skus));
    }

    [Fact]
    public async Task Checkout_RepeatAfterTheSkuWasDeactivated_StillReturnsTheOrder()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = CartApi.NewCustomer(factory);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var sku = await CreateSkuAsync(admin, product.Id, 1_000_000m);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (sku.Id, 5));
        var key = Guid.NewGuid().ToString();
        var body = CheckoutBody("Hà Nội", (sku.Id, 1));
        var created = await CheckoutAsync(customer, body, key);

        var deactivated = await admin.PutAsJsonAsync($"/api/admin/products/{product.Id}/skus/{sku.Id}",
            SkuRequest(sku.SkuCode, 1_000_000m, isActive: false), Token);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        var repeated = await ReadOrderAsync(await PostCheckoutAsync(customer, body, key), HttpStatusCode.OK);

        Assert.Equal(created.Id, repeated.Id);
    }

    [Fact]
    public async Task Checkout_FailedAttemptRetriedWithTheSameKey_RunsAgainAndCanSucceed()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var customer = CartApi.NewCustomer(factory);
        var (warehouse, skus) = await StockAsync(admin, 1, units: 1);
        var key = Guid.NewGuid().ToString();
        var body = CheckoutBody("Hà Nội", (skus[0], 3));

        var shortProblem = await ProblemResponse.ReadAsync(await PostCheckoutAsync(customer, body, key));
        await InventoryApi.ReceiveAsync(admin, warehouse, (skus[0], 2));
        var retried = await ReadOrderAsync(await PostCheckoutAsync(customer, body, key), HttpStatusCode.Created);

        Assert.Equal("out_of_stock", shortProblem.Code);
        Assert.Equal("PendingPayment", retried.Status);
        Assert.Equal([3], await ReservedAsync(admin, warehouse, skus));
    }

    [Fact]
    public async Task Checkout_TwoCustomersWithTheSameKey_EachGetTheirOwnOrder()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var first = CartApi.NewCustomer(factory);
        using var second = CartApi.NewCustomer(factory);
        var (warehouse, skus) = await StockAsync(admin, 1);
        var key = Guid.NewGuid().ToString();
        var body = CheckoutBody("Hà Nội", (skus[0], 1));

        var firstOrder = await CheckoutAsync(first, body, key);
        var secondOrder = await CheckoutAsync(second, body, key);

        Assert.NotEqual(firstOrder.Id, secondOrder.Id);
        Assert.Equal([2], await ReservedAsync(admin, warehouse, skus));
    }

    /// <summary>A new warehouse holding <paramref name="units"/> of each of <paramref name="skuCount"/> new SKUs.</summary>
    private static async Task<(Guid WarehouseId, List<Guid> Skus)> StockAsync(
        HttpClient admin, int skuCount, int units = 5)
    {
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount);
        await InventoryApi.ReceiveAsync(admin, warehouseId, skus.Select(sku => (sku, units)).ToArray());
        return (warehouseId, skus);
    }

    /// <summary>Reserved units of each SKU, in the order given, in the warehouse.</summary>
    private static async Task<List<int>> ReservedAsync(HttpClient admin, Guid warehouseId, List<Guid> skus)
    {
        var items = (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}")).Items;
        return skus.Select(sku => items.Single(item => item.SkuId == sku).Reserved).ToList();
    }
}
