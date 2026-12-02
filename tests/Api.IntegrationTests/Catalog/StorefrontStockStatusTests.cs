using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Catalog;

/// <summary>
/// GET /api/products/{slug}/stock-status: the stock status of each active SKU, never a quantity (Workflow.md §7.1,
/// §9; issue #51). Each test uses its own warehouses and SKUs, so the shared database never mixes their stock.
/// </summary>
public sealed class StorefrontStockStatusTests(PostgresFixture postgres)
{
    [Fact]
    public async Task StockStatus_StockInTwoActiveWarehouses_ReturnsTotalStatusPerActiveSkuWithoutQuantities()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var visitor = factory.CreateApiClient();
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var dear = await CreateSkuAsync(admin, product.Id, 9_000_000m);
        var inactive = await CreateSkuAsync(admin, product.Id, 1_000_000m, isActive: false);
        var cheap = await CreateSkuAsync(admin, product.Id, 5_000_000m);
        var first = await InventoryApi.CreateWarehouseAsync(admin);
        var second = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, first.Id, (cheap.Id, 3), (inactive.Id, 50));
        await InventoryApi.ReceiveAsync(admin, second.Id, (cheap.Id, 4));

        var response = await visitor.GetAsync($"/api/products/{product.Slug}/stock-status", Token);
        var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // 3 + 4 = 7 available over both warehouses; the dear SKU has no stock item at all.
        Assert.Equal([(cheap.Id, "InStock"), (dear.Id, "OutOfStock")], Statuses(json));
        Assert.All(json.GetProperty("items").EnumerateArray(),
            item => Assert.Equal(["skuId", "status"], PropertyNames(item).Order()));
    }

    [Fact]
    public async Task StockStatus_WarehouseDeactivated_IgnoresItsUnits()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (product, sku) = await ProductWithOneSkuAsync(admin);
        var first = await InventoryApi.CreateWarehouseAsync(admin);
        var second = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, first.Id, (sku, 3));
        await InventoryApi.ReceiveAsync(admin, second.Id, (sku, 4));

        var response = await admin.PutAsJsonAsync($"/api/admin/warehouses/{second.Id}",
            new { name = second.Name, city = second.City, isActive = false }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Only the 3 units in the active warehouse count: the 4 in the inactive one cannot be reserved.
        Assert.Equal([(sku, "LowStock")], await GetStatusesAsync(factory, product));
    }

    [Theory]
    [InlineData(1, 0, "LowStock")]
    [InlineData(2, 3, "LowStock")] // 5 in total: the last count that is still low
    [InlineData(3, 3, "InStock")] // 6 in total
    public async Task StockStatus_TotalAtTheThresholds_ReturnsLowStockUpTo5AndInStockFrom6(int inFirst, int inSecond, string expected)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (product, sku) = await ProductWithOneSkuAsync(admin);
        await InventoryApi.ReceiveAsync(admin, (await InventoryApi.CreateWarehouseAsync(admin)).Id, (sku, inFirst));
        if (inSecond > 0)
        {
            await InventoryApi.ReceiveAsync(admin, (await InventoryApi.CreateWarehouseAsync(admin)).Id, (sku, inSecond));
        }

        Assert.Equal([(sku, expected)], await GetStatusesAsync(factory, product));
    }

    [Fact]
    public async Task StockStatus_StockItemAdjustedToZero_ReturnsOutOfStock()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (product, sku) = await ProductWithOneSkuAsync(admin);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (sku, 2));
        await InventoryApi.ReadCreatedAdjustmentAsync(admin, sku, warehouse.Id, -2, "Damaged");

        Assert.Equal([(sku, "OutOfStock")], await GetStatusesAsync(factory, product));
    }

    [Fact]
    public async Task StockStatus_SomeUnitsReserved_CountsOnlyAvailableUnits()
    {
        // A database of its own: Reserved is set directly, which the shared database must never see.
        var connectionString = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(connectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (product, sku) = await ProductWithOneSkuAsync(admin);
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (sku, 8));
        await new StockLedger(connectionString).SetReservedAsync(sku, warehouse.Id, 3); // 8 on hand, 5 available

        Assert.Equal([(sku, "LowStock")], await GetStatusesAsync(factory, product));
    }

    [Fact]
    public async Task StockStatus_HiddenOrUnknownProduct_Returns404()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var visitor = factory.CreateApiClient();
        var hidden = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id, isActive: false);
        await CreateSkuAsync(admin, hidden.Id, 1_000_000m);

        var hiddenProblem = await ProblemResponse.ReadAsync(
            await visitor.GetAsync($"/api/products/{hidden.Slug}/stock-status", Token));
        var unknownProblem = await ProblemResponse.ReadAsync(
            await visitor.GetAsync($"/api/products/{UniqueName("khong-co")}/stock-status", Token));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (hiddenProblem.Status, hiddenProblem.Code));
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (unknownProblem.Status, unknownProblem.Code));
    }

    private static async Task<(ProductBody Product, Guid SkuId)> ProductWithOneSkuAsync(HttpClient admin)
    {
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        return (product, (await CreateSkuAsync(admin, product.Id, 1_000_000m)).Id);
    }

    /// <summary>The statuses an anonymous visitor sees for the product.</summary>
    private static async Task<IEnumerable<(Guid SkuId, string? Status)>> GetStatusesAsync(
        GearnixApiFactory factory, ProductBody product)
    {
        using var visitor = factory.CreateApiClient();
        return Statuses(await ReadJsonAsync(await visitor.GetAsync($"/api/products/{product.Slug}/stock-status", Token)));
    }

    private static IEnumerable<(Guid SkuId, string? Status)> Statuses(JsonElement json) =>
        json.GetProperty("items").EnumerateArray()
            .Select(item => (item.GetProperty("skuId").GetGuid(), item.GetProperty("status").GetString()))
            .ToList();
}
