using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.Data.Seeding;
using Gearnix.Api.IntegrationTests.Catalog;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.Modules.Catalog.Seeding;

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
    public async Task Seed_LoadTestWithoutDemoPasswords_SeedsTheCatalog()
    {
        // LoadTest has no demo accounts, so it needs none of their passwords; the catalog is still seeded.
        await using var factory = new GearnixApiFactory(postgres.ConnectionString, "LoadTest");
        using var visitor = factory.CreateApiClient();

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, Token));

        var flash = await visitor.GetAsync("/api/products/tai-nghe-kivo-flash", Token);
        Assert.Equal(HttpStatusCode.OK, flash.StatusCode);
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
        Assert.Equal(
            ["CPU", "RAM", "Ổ cứng SSD", "Card đồ họa"],
            topLevel.Single(item => item.Name == "Linh kiện PC").Children.Select(child => child.Name));
        Assert.Empty(topLevel.Single(item => item.Name == "Điện thoại").Children);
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
        new(postgres.ConnectionString, "Development", new Dictionary<string, string?>
        {
            ["Seed:StaffPassword"] = staffPassword,
            ["Seed:AdminPassword"] = adminPassword,
            ["Seed:CustomerPassword"] = customerPassword,
        });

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
