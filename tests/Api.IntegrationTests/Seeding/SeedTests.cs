using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.Data.Seeding;
using Gearnix.Api.IntegrationTests.Catalog;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;
using Gearnix.Api.Modules.Catalog.Seeding;
using Gearnix.Api.Modules.Inventory.Seeding;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Seeding;

/// <summary>
/// The seed command (Workflow.md §13.4). All seed tests live in this one class, so they run one after another and
/// never seed the shared database at the same moment; other tests use unique names and are not affected.
/// </summary>
public sealed class SeedTests(PostgresFixture postgres)
{
    private static readonly string[] SeededTopLevel = ["Điện thoại", "Laptop", "Linh kiện PC", "Phụ kiện"];

    private static readonly string[] SeededLeaves =
    [
        "Điện thoại", "Laptop văn phòng", "Laptop gaming", "CPU", "RAM", "Ổ cứng SSD", "Card đồ họa",
        "Tai nghe", "Chuột & bàn phím", "Sạc & cáp",
    ];

    private const string StaffPassword = "staff demo password";
    private const string AdminPassword = "admin demo password";
    private const string CustomerPassword = "customer demo password";

    [Fact]
    public async Task Seed_DevelopmentTwice_SucceedsAndDemoAccountsCanSignIn()
    {
        await using var factory = DevelopmentFactory(StaffPassword, AdminPassword);

        var first = await SeedCommand.RunAsync(factory.Services, Token);
        var second = await SeedCommand.RunAsync(factory.Services, Token);

        Assert.Equal(0, first);
        Assert.Equal(0, second);
        Assert.Equal("WarehouseStaff", await SignInRoleAsync(factory, "staff@demo.local", StaffPassword));
        Assert.Equal("Admin", await SignInRoleAsync(factory, "admin@demo.local", AdminPassword));
        Assert.Equal("Customer", await SignInRoleAsync(factory, "customer1@demo.local", CustomerPassword));
        Assert.Equal("Customer", await SignInRoleAsync(factory, "customer2@demo.local", CustomerPassword));
    }

    [Fact]
    public async Task Seed_DevelopmentWithoutCustomerPassword_FailsWithClearMessage()
    {
        await using var factory = DevelopmentFactory(StaffPassword, AdminPassword, customerPassword: "");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SeedCommand.RunAsync(factory.Services, Token));

        Assert.Contains("Seed:CustomerPassword", error.Message);
    }

    [Fact]
    public async Task Seed_LoadTestOnFreshDatabase_SeedsTheCatalogButNoDemoAccount()
    {
        // A database of its own: the shared one already has the demo accounts from the Development tests.
        // LoadTest needs none of the demo passwords, because it creates none of the demo accounts.
        await using var factory = new GearnixApiFactory(await postgres.CreateFreshDatabaseAsync(Token), "LoadTest");
        using var visitor = factory.CreateApiClient();

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));

        var flash = await visitor.GetAsync("/api/products/tai-nghe-kivo-flash", Token);
        Assert.Equal(HttpStatusCode.OK, flash.StatusCode);
        foreach (var email in new[] { "customer1@demo.local", "customer2@demo.local", "staff@demo.local", "admin@demo.local" })
        {
            var login = await visitor.PostAsJsonAsync("/api/auth/login", new { email, password = CustomerPassword }, Token);
            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        }
    }

    [Fact]
    public async Task Seed_AfterARunStoppedBetweenAProductAndItsSkus_AddsTheMissingSkusOnly()
    {
        await using var factory = new GearnixApiFactory(
            await postgres.CreateFreshDatabaseAsync(Token), "Development", DemoPasswords(CustomerPassword));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        // What an interrupted run leaves behind: a seeded category and product saved, none of the product's SKUs.
        var accessories = await CreateCategoryAsync(admin, "Phụ kiện", sortOrder: 3);
        var headphones = await CreateCategoryAsync(admin, "Tai nghe", accessories.Id);
        var pods = await CreateProductAsync(admin, headphones.Id, "Tai nghe Zenra Pods", brand: "Zenra");

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));

        var after = await GetProductAsync(admin, pods.Id);
        Assert.Equal(["ZEN-PODS-BLK", "ZEN-PODS-WHT", "ZEN-PODS-BLU"], after.Skus.Select(sku => sku.SkuCode));
        var inCategory = await admin.GetFromJsonAsync<PageBody<ProductListItemBody>>(
            $"/api/admin/products?categoryId={headphones.Id}&pageSize=100", Token);
        Assert.Single(inCategory!.Items, item => item.Slug.StartsWith("tai-nghe-zenra-pods", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Seed_DevelopmentWithoutDemoPassword_FailsWithClearMessage()
    {
        await using var factory = DevelopmentFactory(staffPassword: "", AdminPassword);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SeedCommand.RunAsync(factory.Services, Token));

        Assert.Contains("Seed:StaffPassword", error.Message);
    }

    [Fact]
    public async Task Seed_TestEnvironment_RefusesWithExitCode1()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);

        var exitCode = await SeedCommand.RunAsync(factory.Services, Token);

        Assert.Equal(1, exitCode);
    }

    [Fact]
    public async Task Seed_DevelopmentTwice_CatalogTreeAndProductsExistOnce()
    {
        await using var factory = DevelopmentFactory(StaffPassword, AdminPassword);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var seeded = CatalogSeedData.BuildProducts();

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var afterFirst = await CountSeededAsync(admin);
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var afterSecond = await CountSeededAsync(admin);

        Assert.Equal((seeded.Count, seeded.Sum(product => product.Skus.Count)), afterFirst);
        Assert.Equal(afterFirst, afterSecond);
        var tree = (await admin.GetFromJsonAsync<CategoryTreeBody>("/api/categories", Token))!;
        var topLevel = tree.Items.Where(item => SeededTopLevel.Contains(item.Name)).ToList();
        Assert.Equal(SeededTopLevel, topLevel.Select(item => item.Name));
        string[] Children(string name) => topLevel.Single(item => item.Name == name).Children.Select(c => c.Name).ToArray();
        Assert.Empty(Children("Điện thoại"));
        Assert.Equal(["Laptop văn phòng", "Laptop gaming"], Children("Laptop"));
        Assert.Equal(["CPU", "RAM", "Ổ cứng SSD", "Card đồ họa"], Children("Linh kiện PC"));
        Assert.Equal(["Tai nghe", "Chuột & bàn phím", "Sạc & cáp"], Children("Phụ kiện"));
    }

    [Fact]
    public async Task Seed_Development_StorefrontShowsOnlyVisibleSeededProducts()
    {
        await using var factory = DevelopmentFactory(StaffPassword, AdminPassword);
        using var visitor = factory.CreateApiClient();
        var seeded = CatalogSeedData.BuildProducts();
        var visible = seeded.Count(product => product.Request.IsActive && product.Skus.Any(sku => sku.IsActive));

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var tree = (await visitor.GetFromJsonAsync<CategoryTreeBody>("/api/categories", Token))!;
        var listed = 0;
        foreach (var top in tree.Items.Where(item => SeededTopLevel.Contains(item.Name)))
        {
            var page = await visitor.GetFromJsonAsync<PageBody<StorefrontProductBody>>(
                $"/api/products?categoryId={top.Id}&pageSize=100", Token);
            listed += page!.TotalCount;
        }

        Assert.Equal(visible, listed);
        Assert.True(seeded.Count > visible); // some seeded products are hidden on purpose
        var flash = (await visitor.GetFromJsonAsync<StorefrontProductPageBody>("/api/products/tai-nghe-kivo-flash", Token))!;
        Assert.Equal(CatalogSeedCodes.FlashBuySku, Assert.Single(flash.Skus).SkuCode);
    }

    [Fact]
    public async Task Seed_AfterAdminRenamedASeededProduct_KeepsTheNewName()
    {
        await using var factory = DevelopmentFactory(StaffPassword, AdminPassword);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var id = (await admin.GetFromJsonAsync<StorefrontProductPageBody>("/api/products/dien-thoai-kivo-pulse-mini", Token))!.Id;
        var before = await GetProductAsync(admin, id);
        var newName = UniqueName("Đổi tên bởi Admin");
        var update = await admin.PutAsJsonAsync($"/api/admin/products/{id}", new
        {
            categoryId = before.CategoryId,
            name = newName,
            brand = before.Brand,
            description = before.Description,
            specs = before.Specs,
            isActive = before.IsActive, // left visible: the other seed tests count visible products
        }, Token);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var after = await GetProductAsync(admin, id);

        // Found again by its slug (which a rename never changes), so it is neither recreated nor reset.
        Assert.Equal(newName, after.Name);
        Assert.Equal(before.Skus.Count, after.Skus.Count);
        var page = await admin.GetFromJsonAsync<PageBody<ProductListItemBody>>(
            $"/api/admin/products?categoryId={before.CategoryId}&pageSize=100", Token);
        Assert.DoesNotContain(page!.Items, item => item.Slug.StartsWith("dien-thoai-kivo-pulse-mini-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Seed_DevelopmentTwice_CreatesTheThreeWarehousesOnce()
    {
        // A database of its own, so the list holds only what seeding created.
        await using var factory = new GearnixApiFactory(
            await postgres.CreateFreshDatabaseAsync(Token), "Development", DemoPasswords(CustomerPassword));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var page = (await admin.GetFromJsonAsync<PageBody<WarehouseBody>>("/api/admin/warehouses", Token))!;

        Assert.Equal(
            [("DN01", "Kho Đà Nẵng", "Đà Nẵng", true), ("HCM01", "Kho TP.HCM", "TP.HCM", true), ("HN01", "Kho Hà Nội", "Hà Nội", true)],
            page.Items.Select(w => (w.Code, w.Name, w.City, w.IsActive)));
        Assert.Equal(3, page.TotalCount);
    }

    [Fact]
    public async Task Seed_LoadTestOnFreshDatabase_SeedsTheWarehouses()
    {
        await using var factory = new GearnixApiFactory(await postgres.CreateFreshDatabaseAsync(Token), "LoadTest");
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var page = (await admin.GetFromJsonAsync<PageBody<WarehouseBody>>("/api/admin/warehouses", Token))!;

        Assert.Equal(["DN01", "HCM01", "HN01"], page.Items.Select(w => w.Code));
    }

    [Fact]
    public async Task Seed_AfterAdminEditedASeededWarehouse_KeepsTheEdit()
    {
        await using var factory = new GearnixApiFactory(
            await postgres.CreateFreshDatabaseAsync(Token), "Development", DemoPasswords(CustomerPassword));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var page = (await admin.GetFromJsonAsync<PageBody<WarehouseBody>>("/api/admin/warehouses", Token))!;
        var hanoi = page.Items.Single(w => w.Code == "HN01");
        var update = await admin.PutAsJsonAsync($"/api/admin/warehouses/{hanoi.Id}",
            new { name = "Kho Hà Nội (cũ)", city = "Hà Nội", isActive = false }, Token);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var after = (await admin.GetFromJsonAsync<PageBody<WarehouseBody>>("/api/admin/warehouses", Token))!;

        // Found again by its code, so it is neither recreated nor reset.
        var hanoiAfter = after.Items.Single(w => w.Code == "HN01");
        Assert.Equal(("Kho Hà Nội (cũ)", false), (hanoiAfter.Name, hanoiAfter.IsActive));
        Assert.Equal(3, after.TotalCount);
    }

    [Fact]
    public async Task Seed_DevelopmentTwice_CreatesInitialStockOnceThroughGoodsReceipts()
    {
        // A database of its own, so the totals hold only what seeding created.
        var connectionString = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(connectionString, "Development", DemoPasswords(CustomerPassword));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var ledger = new StockLedger(connectionString);

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var afterFirst = await ledger.ReadTotalsAsync(SeedActor.Id);
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var afterSecond = await ledger.ReadTotalsAsync(SeedActor.Id);

        Assert.True(afterFirst.StockItems > 0);
        Assert.Equal(afterFirst.StockItems, afterFirst.Movements); // one Receipt movement per seeded stock item
        Assert.Equal(0, afterFirst.OtherMovements); // every movement is a Receipt by the seed actor
        Assert.True(afterFirst.SkusWithStock < CatalogSeedData.BuildProducts().Sum(p => p.Skus.Count)); // some are out of stock
        Assert.Equal(afterFirst, afterSecond); // the second run added nothing
        var warehouses = (await admin.GetFromJsonAsync<PageBody<WarehouseBody>>("/api/admin/warehouses", Token))!;
        Assert.Empty(await ledger.FindLedgerMismatchesAsync(warehouses.Items.Select(w => w.Id).ToList()));
    }

    [Fact]
    public async Task Seed_Development_FlashBuySkuHasExactlyOneUnitInHN01Only()
    {
        var connectionString = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(connectionString, "Development", DemoPasswords(CustomerPassword));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));
        var flash = (await admin.GetFromJsonAsync<StorefrontProductPageBody>("/api/products/tai-nghe-kivo-flash", Token))!;
        var warehouses = (await admin.GetFromJsonAsync<PageBody<WarehouseBody>>("/api/admin/warehouses", Token))!;
        var hanoi = warehouses.Items.Single(w => w.Code == "HN01").Id;

        var onHand = await new StockLedger(connectionString).ReadOnHandByWarehouseAsync(flash.Skus.Single().Id);

        Assert.Equal(new Dictionary<Guid, int> { [hanoi] = 1 }, onHand);
    }

    [Fact]
    public async Task Seed_LoadTestOnFreshDatabase_SeedsInitialStock()
    {
        var connectionString = await postgres.CreateFreshDatabaseAsync(Token);
        await using var factory = new GearnixApiFactory(connectionString, "LoadTest");

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));

        Assert.True((await new StockLedger(connectionString).ReadTotalsAsync(SeedActor.Id)).StockItems > 0);
    }

    /// <summary>Seeded products and SKUs, counted through the admin list of every seeded leaf category.</summary>
    private static async Task<(int Products, int Skus)> CountSeededAsync(HttpClient admin)
    {
        var tree = (await admin.GetFromJsonAsync<CategoryTreeBody>("/api/categories", Token))!;
        var leafIds = tree.Items
            .Where(item => SeededTopLevel.Contains(item.Name))
            .SelectMany(item => item.Children.Count == 0
                ? [(item.Id, item.Name)]
                : item.Children.Select(child => (child.Id, child.Name)))
            .Where(leaf => SeededLeaves.Contains(leaf.Name))
            .Select(leaf => leaf.Id);
        var products = 0;
        var skus = 0;
        foreach (var leafId in leafIds)
        {
            var page = await admin.GetFromJsonAsync<PageBody<ProductListItemBody>>(
                $"/api/admin/products?categoryId={leafId}&pageSize=100", Token);
            products += page!.TotalCount;
            skus += page.Items.Sum(item => item.SkuCount);
        }

        return (products, skus);
    }

    private GearnixApiFactory DevelopmentFactory(
        string staffPassword, string adminPassword, string customerPassword = CustomerPassword) =>
        new(postgres.ConnectionString, "Development", DemoPasswords(customerPassword, staffPassword, adminPassword));

    private static Dictionary<string, string?> DemoPasswords(
        string customerPassword, string staffPassword = StaffPassword, string adminPassword = AdminPassword) => new()
        {
            ["Seed:StaffPassword"] = staffPassword,
            ["Seed:AdminPassword"] = adminPassword,
            ["Seed:CustomerPassword"] = customerPassword,
        };

    private static async Task<string?> SignInRoleAsync(GearnixApiFactory factory, string email, string password)
    {
        using var client = factory.CreateApiClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password }, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<MeBody>(Token);
        return me?.Role;
    }

    private sealed record MeBody(string Role);
}
