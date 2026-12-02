using System.Net;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// GET /api/admin/stock: the stock overview, page-based, with Catalog's SKU code and product name next to Inventory's
/// quantities (Workflow.md §9; issue #48; ADR 0011). The database is shared, so most tests filter by a warehouse of
/// their own.
/// </summary>
public sealed class AdminStockOverviewTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Overview_ShowsEachStockItemWithSkuCodeProductNameWarehouseAndQuantities()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id, name: UniqueName("Nova X"));
        var sku = await CreateSkuAsync(admin, product.Id, 1_000_000m);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (sku.Id, 12));

        var page = await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouse.Id}");

        var item = Assert.Single(page.Items);
        Assert.Equal(
            (sku.Id, sku.SkuCode, product.Name, warehouse.Id, warehouse.Code, true, 12, 0, 12),
            (item.SkuId, item.SkuCode, item.ProductName, item.WarehouseId, item.WarehouseCode, item.WarehouseIsActive,
                item.OnHand, item.Reserved, item.Available));
        Assert.Equal((1, 20, 1), (page.Page, page.PageSize, page.TotalCount));
    }

    [Fact]
    public async Task Overview_ListsLeastAvailableFirst_IncludingEmptyStockItems_AndPagesWithATotalCount()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 4);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5), (skus[1], 6), (skus[2], 3), (skus[3], 20));
        await InventoryApi.ReadCreatedAdjustmentAsync(admin, skus[2], warehouseId, -3); // OnHand 0: still listed

        var all = await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}");
        var secondPage = await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}&page=2&pageSize=2");

        Assert.Equal([(skus[2], 0), (skus[0], 5), (skus[1], 6), (skus[3], 20)], all.Items.Select(i => (i.SkuId, i.Available)));
        Assert.Equal(4, all.TotalCount);
        Assert.Equal([skus[1], skus[3]], secondPage.Items.Select(i => i.SkuId));
        Assert.Equal((2, 2, 4), (secondPage.Page, secondPage.PageSize, secondPage.TotalCount));
    }

    [Fact]
    public async Task Overview_LowStock_KeepsItemsWithFiveOrFewerAvailable_ZeroIncluded()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 3);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5), (skus[1], 6), (skus[2], 2));
        await InventoryApi.ReadCreatedAdjustmentAsync(admin, skus[2], warehouseId, -2);

        var page = await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}&lowStock=true");

        Assert.Equal([(skus[2], 0), (skus[0], 5)], page.Items.Select(i => (i.SkuId, i.Available)));
        Assert.Equal(2, page.TotalCount);
    }

    [Fact]
    public async Task Overview_BySku_ShowsItInEveryWarehouse_AndCombinesWithTheOtherFilters()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        // The codes sort the other way round from Available, so the test shows that Available decides first.
        var codeStem = InventoryApi.UniqueWarehouseCode()[..9];
        var first = (await InventoryApi.CreateWarehouseAsync(admin, code: codeStem + "A")).Id;
        var second = (await InventoryApi.CreateWarehouseAsync(admin, code: codeStem + "B")).Id;
        var (_, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, first, (skus[0], 9));
        await InventoryApi.ReceiveAsync(admin, second, (skus[0], 4));

        var bySku = await InventoryApi.GetOverviewAsync(admin, $"skuId={skus[0]}");
        var bySkuAndWarehouse = await InventoryApi.GetOverviewAsync(admin, $"skuId={skus[0]}&warehouseId={first}");
        var bySkuLowStock = await InventoryApi.GetOverviewAsync(admin, $"skuId={skus[0]}&lowStock=true");

        Assert.Equal([(second, 4), (first, 9)], bySku.Items.Select(i => (i.WarehouseId, i.Available)));
        Assert.Equal([first], bySkuAndWarehouse.Items.Select(i => i.WarehouseId));
        Assert.Equal([second], bySkuLowStock.Items.Select(i => i.WarehouseId));
    }

    [Fact]
    public async Task Overview_SameAvailable_IsOrderedByWarehouseCode()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var codeStem = InventoryApi.UniqueWarehouseCode()[..9];
        var later = (await InventoryApi.CreateWarehouseAsync(admin, code: codeStem + "B")).Id; // created first
        var earlier = (await InventoryApi.CreateWarehouseAsync(admin, code: codeStem + "A")).Id;
        var (_, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, later, (skus[0], 4));
        await InventoryApi.ReceiveAsync(admin, earlier, (skus[0], 4));

        var page = await InventoryApi.GetOverviewAsync(admin, $"skuId={skus[0]}");

        Assert.Equal([earlier, later], page.Items.Select(i => i.WarehouseId));
    }

    [Fact]
    public async Task Overview_InactiveWarehouse_IsListedAndMarkedInactive()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin, isActive: false);
        var (_, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (skus[0], 3));

        var item = Assert.Single((await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouse.Id}")).Items);

        Assert.False(item.WarehouseIsActive);
    }

    [Fact]
    public async Task Overview_Available_IsOnHandMinusReserved_AndDrivesTheLowStockFilter()
    {
        // A database of its own: Reserved is set directly, which the shared database must never see.
        var connectionString = await postgres.CreateFreshDatabaseAsync(InventoryApi.Token);
        await using var factory = new GearnixApiFactory(connectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 8));
        await new StockLedger(connectionString).SetReservedAsync(skus[0], warehouseId, 3); // 5 available

        var item = Assert.Single(
            (await InventoryApi.GetOverviewAsync(admin, $"warehouseId={warehouseId}&lowStock=true")).Items);

        Assert.Equal((8, 3, 5), (item.OnHand, item.Reserved, item.Available));
    }

    [Fact]
    public async Task Overview_WarehouseStaff_CanReadIt()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), "WarehouseStaff");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 2));

        var page = await InventoryApi.GetOverviewAsync(staff, $"warehouseId={warehouseId}");

        Assert.Equal([skus[0]], page.Items.Select(i => i.SkuId));
    }

    [Theory]
    [InlineData("/api/admin/stock")]
    [InlineData("/api/admin/stock/movements")]
    public async Task StockViews_Customer_Gets403(string path)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = factory.CreateApiClientAs(Guid.CreateVersion7(), "Customer");

        var response = await customer.GetAsync(path + $"?skuId={Guid.CreateVersion7()}&warehouseId={Guid.CreateVersion7()}",
            InventoryApi.Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/admin/stock")]
    [InlineData("/api/admin/stock/movements")]
    public async Task StockViews_Anonymous_Gets401(string path)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var anonymous = factory.CreateApiClient();

        var response = await anonymous.GetAsync(path + $"?skuId={Guid.CreateVersion7()}&warehouseId={Guid.CreateVersion7()}",
            InventoryApi.Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("skuId=not-a-guid", "skuId")]
    public async Task Overview_InvalidQuery_Returns400ValidationFailed(string query, string field)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), "WarehouseStaff");

        var problem = await ProblemResponse.ReadAsync(await staff.GetAsync("/api/admin/stock?" + query, InventoryApi.Token));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty(field, out _), problem.RawBody);
    }
}
