using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Catalog.Dtos;

namespace Gearnix.Api.Modules.Catalog.Seeding;

/// <summary>
/// Seeds the demo catalog (Workflow.md §13.4) through the same services the Admin endpoints use, so slugs, search
/// names and min prices follow the normal rules. Idempotent by natural keys: categories and products are found by
/// slug, SKUs by code. A missing item is created; an existing one is left exactly as it is, even if an Admin has
/// changed it. A run that stopped half-way is completed by the next one.
/// The key decides on its own: an item an Admin created with a seeded name (same slug) is treated as the seeded one,
/// and a seeded SKU code that already exists, on any product, is not created again. In Development and Demo, where
/// seeding runs before anyone edits the catalog, that is the wanted behaviour.
/// </summary>
public sealed class CatalogSeeder(
    CategoryRepository categoryRepository,
    CategoryService categoryService,
    ProductRepository productRepository,
    ProductService productService,
    ILogger<CatalogSeeder> logger)
{
    /// <returns>
    /// The id of every seeded SKU, by SKU code. The seed command passes them on to the stock seeder, which must not
    /// read Catalog data itself (ADR 0010).
    /// </returns>
    public async Task<IReadOnlyDictionary<string, Guid>> SeedAsync(CancellationToken cancellationToken)
    {
        var counts = new SeedCounts();
        var categoryIds = await SeedCategoriesAsync(counts, cancellationToken);
        var products = CatalogSeedData.BuildProducts();

        // What already exists is read up front, in two queries, instead of one query per item.
        var productIds = await productRepository.GetIdsBySlugsAsync(
            products.Select(product => product.Slug).ToList(), cancellationToken);
        var existingCodes = await productRepository.GetExistingSkuCodesAsync(
            products.SelectMany(product => product.Skus).Select(sku => sku.SkuCode).ToList(), cancellationToken);

        foreach (var product in products)
        {
            if (productIds.TryGetValue(product.Slug, out var productId))
            {
                counts.ProductsSkipped++;
            }
            else
            {
                var request = product.Request with { CategoryId = categoryIds[VietnameseText.ToSlug(product.CategoryName)] };
                productId = Created(await productService.CreateAsync(request, cancellationToken), request.Name).Id;
                counts.ProductsCreated++;
            }

            // Checked for existing products too: a product saved before an interrupted run may still lack SKUs.
            foreach (var sku in product.Skus)
            {
                if (existingCodes.Contains(sku.SkuCode))
                {
                    counts.SkusSkipped++;
                    continue;
                }

                Created(await productService.CreateSkuAsync(productId, sku, cancellationToken), sku.SkuCode);
                counts.SkusCreated++;
            }
        }

        logger.LogInformation(
            "Catalog seed: categories {CategoriesCreated} created, {CategoriesSkipped} kept; "
            + "products {ProductsCreated} created, {ProductsSkipped} kept; SKUs {SkusCreated} created, {SkusSkipped} kept",
            counts.CategoriesCreated, counts.CategoriesSkipped, counts.ProductsCreated, counts.ProductsSkipped,
            counts.SkusCreated, counts.SkusSkipped);

        return await productRepository.GetSkuIdsByCodesAsync(
            products.SelectMany(product => product.Skus).Select(sku => sku.SkuCode).ToList(), cancellationToken);
    }

    /// <summary>Creates the missing categories, parents before children; returns every seeded category's id by slug.</summary>
    private async Task<Dictionary<string, Guid>> SeedCategoriesAsync(SeedCounts counts, CancellationToken cancellationToken)
    {
        var ids = await categoryRepository.GetIdsBySlugsAsync(CatalogSeedData.CategorySlugs(), cancellationToken);

        for (var i = 0; i < CatalogSeedData.Categories.Count; i++)
        {
            var category = CatalogSeedData.Categories[i];
            var parentId = await EnsureCategoryAsync(new CategoryRequest(category.Name, null, i));
            for (var j = 0; j < category.Children.Count; j++)
            {
                await EnsureCategoryAsync(new CategoryRequest(category.Children[j], parentId, j));
            }
        }

        return ids;

        async Task<Guid> EnsureCategoryAsync(CategoryRequest request)
        {
            var slug = VietnameseText.ToSlug(request.Name);
            if (ids.TryGetValue(slug, out var id))
            {
                counts.CategoriesSkipped++;
                return id;
            }

            id = Created(await categoryService.CreateAsync(request, cancellationToken), request.Name).Id;
            ids[slug] = id;
            counts.CategoriesCreated++;
            return id;
        }
    }

    /// <summary>Seed data is fixed and unit-tested, so a service error is a bug or a broken database: stop loudly.</summary>
    private static T Created<T>(Result<T> result, string item) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"Seeding '{item}' failed: {result.Error.Code}.");

    private sealed class SeedCounts
    {
        public int CategoriesCreated { get; set; }
        public int CategoriesSkipped { get; set; }
        public int ProductsCreated { get; set; }
        public int ProductsSkipped { get; set; }
        public int SkusCreated { get; set; }
        public int SkusSkipped { get; set; }
    }
}
