using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Catalog;

/// <summary>
/// GET /api/admin/skus: the SKU lookup the staff screens use to pick a SKU (Workflow.md §9; issue #54). All tests
/// share one database, so each one searches for codes and names that only it created.
/// </summary>
public sealed class AdminSkuLookupTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Lookup_StartOfSkuCodeInAnyCase_FindsTheSkusWithThatCodePrefix()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), "WarehouseStaff");
        var stem = UniqueCodeStem();
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        var black = await CreateSkuAsync(admin, product.Id, 1_000_000m, skuCode: stem + "-BLK");
        var white = await CreateSkuAsync(admin, product.Id, 1_000_000m, skuCode: stem + "-WHT");
        await CreateSkuAsync(admin, product.Id, 1_000_000m, skuCode: "X" + stem); // contains the stem, does not start with it

        var page = await LookUpAsync(staff, stem.ToLowerInvariant());

        Assert.Equal([black.Id, white.Id], page.Items.Select(item => item.SkuId));
        Assert.Equal(2, page.TotalCount);
        Assert.Equal((stem + "-BLK", product.Name, "128GB - Đen", true, true),
            (page.Items[0].SkuCode, page.Items[0].ProductName, page.Items[0].VariantName, page.Items[0].SkuIsActive,
                page.Items[0].ProductIsActive));
    }

    [Fact]
    public async Task Lookup_PartOfProductNameWithoutDiacritics_FindsTheProductsSkus()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var token = Guid.CreateVersion7().ToString("N")[^10..];
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id,
            name: $"Bàn phím Độc Quyền {token}");
        var sku = await CreateSkuAsync(admin, product.Id, 1_000_000m);

        var page = await LookUpAsync(admin, $"DOC QUYEN {token}");

        var item = Assert.Single(page.Items);
        Assert.Equal((sku.Id, $"Bàn phím Độc Quyền {token}"), (item.SkuId, item.ProductName));
    }

    [Fact]
    public async Task Lookup_ExactCodeMatch_ComesFirstThenByProductNameAndCode()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var stem = UniqueCodeStem();
        var categoryId = (await CreateCategoryAsync(admin)).Id;
        var zeta = await CreateProductAsync(admin, categoryId, name: UniqueName("Zeta"));
        var alpha = await CreateProductAsync(admin, categoryId, name: UniqueName("Alpha"));
        var exact = await CreateSkuAsync(admin, zeta.Id, 1_000_000m, skuCode: stem); // the code typed in full
        var alphaB = await CreateSkuAsync(admin, alpha.Id, 1_000_000m, skuCode: stem + "-B");
        var alphaA = await CreateSkuAsync(admin, alpha.Id, 1_000_000m, skuCode: stem + "-A");

        var page = await LookUpAsync(admin, stem);

        // Alpha sorts before Zeta, but typing a full code must put that exact SKU on top.
        Assert.Equal([exact.Id, alphaA.Id, alphaB.Id], page.Items.Select(item => item.SkuId));
    }

    [Fact]
    public async Task Lookup_InactiveSkuAndInactiveProduct_AreIncludedWithTheirFlagsAndNoPrice()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var stem = UniqueCodeStem();
        var categoryId = (await CreateCategoryAsync(admin)).Id;
        var active = await CreateProductAsync(admin, categoryId, name: UniqueName("A"));
        var inactive = await CreateProductAsync(admin, categoryId, name: UniqueName("B"), isActive: false);
        await CreateSkuAsync(admin, active.Id, 1_000_000m, isActive: false, skuCode: stem + "-1");
        await CreateSkuAsync(admin, inactive.Id, 1_000_000m, skuCode: stem + "-2");

        var response = await admin.GetAsync($"/api/admin/skus?q={stem}", Token);
        var items = (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray().ToList();

        Assert.Equal(
            [(false, true), (true, false)],
            items.Select(i => (i.GetProperty("skuIsActive").GetBoolean(), i.GetProperty("productIsActive").GetBoolean())));
        Assert.All(items, item => Assert.Equal(
            ["productIsActive", "productName", "skuCode", "skuId", "skuIsActive", "variantName"],
            PropertyNames(item).Order()));
    }

    [Fact]
    public async Task Lookup_MoreMatchesThanAPage_PagesWithATotalCount()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var stem = UniqueCodeStem();
        var product = await CreateProductAsync(admin, (await CreateCategoryAsync(admin)).Id);
        foreach (var suffix in new[] { "1", "2", "3" })
        {
            await CreateSkuAsync(admin, product.Id, 1_000_000m, skuCode: $"{stem}-{suffix}");
        }

        var response = await admin.GetAsync($"/api/admin/skus?q={stem}&page=2&pageSize=2", Token);
        var page = await response.Content.ReadFromJsonAsync<SkuLookupPageBody>(Token);

        Assert.NotNull(page);
        Assert.Equal([$"{stem}-3"], page.Items.Select(item => item.SkuCode));
        Assert.Equal((2, 2, 3), (page.Page, page.PageSize, page.TotalCount));
    }

    [Theory]
    [InlineData("")] // no q at all
    [InlineData("q=a")]
    [InlineData("q=%20a%20")] // 1 character once trimmed
    [InlineData("q=%20%20%20")]
    public async Task Lookup_QueryMissingOrTooShort_Returns400OnQ(string queryString)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), "WarehouseStaff");

        var problem = await ProblemResponse.ReadAsync(await staff.GetAsync($"/api/admin/skus?{queryString}", Token));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty("q", out _), problem.RawBody);
    }

    [Fact]
    public async Task Lookup_QueryLongerThan100Characters_Returns400OnQ()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var staff = factory.CreateApiClientAs(Guid.CreateVersion7(), "WarehouseStaff");

        var problem = await ProblemResponse.ReadAsync(
            await staff.GetAsync($"/api/admin/skus?q={new string('a', 101)}", Token));

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"), (problem.Status, problem.Code));
        Assert.True(problem.Body.GetProperty("errors").TryGetProperty("q", out _), problem.RawBody);
    }

    [Fact]
    public async Task Lookup_Customer_Gets403()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var customer = factory.CreateApiClientAs(Guid.CreateVersion7(), "Customer");

        var response = await customer.GetAsync("/api/admin/skus?q=nova", Token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_Anonymous_Gets401()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var anonymous = factory.CreateApiClient();

        var response = await anonymous.GetAsync("/api/admin/skus?q=nova", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>A 12-character code start no other test uses, e.g. <c>LK3F9A0C1D2E</c>.</summary>
    private static string UniqueCodeStem() => "LK" + Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant();

    private static async Task<SkuLookupPageBody> LookUpAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/admin/skus?q={Uri.EscapeDataString(query)}", Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<SkuLookupPageBody>(Token)
            ?? throw new InvalidOperationException("Empty SKU lookup body.");
    }

    private sealed record SkuLookupPageBody(List<SkuLookupItemBody> Items, int Page, int PageSize, int TotalCount);

    private sealed record SkuLookupItemBody(
        Guid SkuId, string SkuCode, string ProductName, string VariantName, bool SkuIsActive, bool ProductIsActive);
}
