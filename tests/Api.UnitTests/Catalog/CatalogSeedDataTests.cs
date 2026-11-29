using System.Text.Json;

using Gearnix.Api.Modules.Catalog;
using Gearnix.Api.Modules.Catalog.Entities;
using Gearnix.Api.Modules.Catalog.Seeding;
using Gearnix.Api.Modules.Catalog.Validators;

namespace Gearnix.Api.UnitTests.Catalog;

/// <summary>The fixed seed catalog follows the same rules an Admin's input does (Workflow.md §13.4).</summary>
public sealed class CatalogSeedDataTests
{
    private static readonly IReadOnlyList<SeedProduct> Products = CatalogSeedData.BuildProducts();

    [Fact]
    public void Categories_FourTopLevelInAgreedOrder()
    {
        Assert.Equal(
            ["Điện thoại", "Laptop", "Linh kiện PC", "Phụ kiện"],
            CatalogSeedData.Categories.Select(category => category.Name));
        Assert.Equal(
            ["CPU", "RAM", "Ổ cứng SSD", "Card đồ họa"],
            CatalogSeedData.Categories.Single(category => category.Name == "Linh kiện PC").Children);
    }

    [Fact]
    public void Products_SitOnlyInLeafCategories()
    {
        var leaves = CatalogSeedData.Categories
            .SelectMany(category => category.Children.Count == 0 ? [category.Name] : category.Children)
            .ToHashSet();

        Assert.All(Products, product => Assert.Contains(product.CategoryName, leaves));
        Assert.All(leaves, leaf => Assert.Contains(Products, product => product.CategoryName == leaf));
    }

    [Fact]
    public void Counts_About40ProductsAnd120Skus()
    {
        Assert.InRange(Products.Count, 38, 42);
        Assert.InRange(Products.Sum(product => product.Skus.Count), 110, 130);
    }

    [Fact]
    public void HiddenItems_TwoInactiveProductsAboutFiveInactiveSkusAndOneProductWithoutActiveSku()
    {
        var active = Products.Where(product => product.Request.IsActive).ToList();

        Assert.Equal(2, Products.Count(product => !product.Request.IsActive));
        Assert.Single(active, product => product.Skus.All(sku => !sku.IsActive));
        var inactiveSkusInSellableProducts = active
            .Where(product => product.Skus.Any(sku => sku.IsActive))
            .Sum(product => product.Skus.Count(sku => !sku.IsActive));
        Assert.InRange(inactiveSkusInSellableProducts, 4, 6);
    }

    [Fact]
    public void Keys_ProductSlugsAndSkuCodesAreUnique()
    {
        var slugs = Products.Select(product => product.Slug).ToList();
        var codes = Products.SelectMany(product => product.Skus).Select(sku => sku.SkuCode).ToList();
        var categorySlugs = CatalogSeedData.CategorySlugs();

        Assert.Equal(slugs.Count, slugs.Distinct().Count());
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Equal(categorySlugs.Count, categorySlugs.Distinct().Count());
        // Codes are stored upper-cased; the seed already uses that form, so lookups by code match exactly.
        Assert.All(codes, code => Assert.Equal(code, Sku.NormalizeCode(code)));
    }

    [Fact]
    public void Requests_PassTheAdminValidators()
    {
        var productValidator = new ProductRequestValidator();
        var skuValidator = new SkuRequestValidator();

        // The category id is only known at seed time, so a stand-in id is used here.
        Assert.All(Products, product => Assert.True(
            productValidator.Validate(product.Request with { CategoryId = Guid.NewGuid() }).IsValid,
            product.Request.Name));
        Assert.All(Products.SelectMany(product => product.Skus), sku =>
            Assert.True(skuValidator.Validate(sku).IsValid, sku.SkuCode));
    }

    [Fact]
    public void Prices_WholeMultiplesOf10000()
    {
        Assert.All(Products.SelectMany(product => product.Skus), sku => Assert.Equal(0, sku.Price % 10_000m));
    }

    [Theory]
    [InlineData("Điện thoại", 3_000_000, 30_000_000)]
    [InlineData("Laptop văn phòng", 12_000_000, 60_000_000)]
    [InlineData("Laptop gaming", 12_000_000, 60_000_000)]
    [InlineData("Tai nghe", 100_000, 3_000_000)]
    [InlineData("Chuột & bàn phím", 100_000, 3_000_000)]
    [InlineData("Sạc & cáp", 100_000, 3_000_000)]
    public void Prices_WithinTheAgreedRangeOfTheirKind(string category, long min, long max)
    {
        var prices = Products.Where(product => product.CategoryName == category)
            .SelectMany(product => product.Skus).Select(sku => sku.Price).ToList();

        Assert.NotEmpty(prices);
        Assert.All(prices, price => Assert.InRange(price, min, max));
    }

    [Fact]
    public void FlashBuy_OneProductWithTheFixedSingleSku()
    {
        var product = Assert.Single(Products, product => product.Skus.Any(sku => sku.SkuCode == CatalogSeedCodes.FlashBuySku));

        Assert.Equal("Tai nghe Kivo Flash", product.Request.Name);
        Assert.True(product.Request.IsActive);
        Assert.True(Assert.Single(product.Skus).IsActive);
    }

    [Fact]
    public void Brands_OnlyTheFictionalOnes()
    {
        Assert.All(Products, product =>
            Assert.Contains(product.Request.Brand, new[] { "Novatech", "Kivo", "Zenra", "Vexa", "Orvio", "Mekon" }));
    }

    [Fact]
    public void BuildProducts_TwiceGivesIdenticalData()
    {
        var again = CatalogSeedData.BuildProducts();

        Assert.Equal(Serialize(Products), Serialize(again));
    }

    private static string Serialize(IReadOnlyList<SeedProduct> products) => JsonSerializer.Serialize(products);
}
