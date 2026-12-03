using System.Text.Json;

using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data.Configurations;
using Gearnix.Api.Modules.Catalog.Dtos;
using Gearnix.Api.Modules.Catalog.Entities;
using Gearnix.Api.Modules.Inventory;

using Microsoft.EntityFrameworkCore;

namespace Gearnix.Api.Modules.Catalog;

/// <summary>
/// Products and their SKUs: Admin management, and the storefront's read-only views of visible products
/// (Workflow.md §6.1, §9).
/// </summary>
public sealed class ProductService(
    ProductRepository products,
    CategoryRepository categories,
    IInventoryService inventory,
    TimeProvider timeProvider)
{
    public async Task<PagedResponse<ProductListItem>> ListAsync(
        PageRequest page, ProductListFilter filter, CancellationToken cancellationToken)
    {
        // The search text is normalized the same way as the names it is compared with.
        var query = string.IsNullOrWhiteSpace(filter.Q) ? null : VietnameseText.Normalize(filter.Q);
        var (items, totalCount) = await products.ListPageAsync(
            query, filter.CategoryId, filter.IsActive, page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<ProductListItem>(items, page.Page, page.PageSize, totalCount);
    }

    public async Task<PagedResponse<StorefrontProductListItem>> ListVisibleAsync(
        PageRequest page, StorefrontProductFilter filter, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await products.ListVisiblePageAsync(
            filter, ProductSortNames.Parse(filter.Sort), page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<StorefrontProductListItem>(items, page.Page, page.PageSize, totalCount);
    }

    /// <summary>The SKU lookup of the staff screens (Workflow.md §9). The query has passed its validator.</summary>
    public async Task<PagedResponse<SkuLookupItem>> LookUpSkusAsync(
        PageRequest page, SkuLookupQuery query, CancellationToken cancellationToken)
    {
        var text = (query.Q ?? "").Trim();
        // SKU codes are stored upper case (Sku.NormalizeCode), so the typed start is compared the same way.
        // Product names are compared in their normalized form, so "doc quyen" finds "Độc Quyền" (§10).
        var (items, totalCount) = await products.LookUpSkusPageAsync(
            Sku.NormalizeCode(text), VietnameseText.Normalize(text), page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<SkuLookupItem>(items, page.Page, page.PageSize, totalCount);
    }

    /// <summary>A product the storefront hides gets the same 404 as one that does not exist.</summary>
    public async Task<Result<StorefrontProduct>> GetVisibleAsync(string slug, CancellationToken cancellationToken) =>
        await products.GetVisibleBySlugAsync(slug, cancellationToken) is { } product ? product : CatalogErrors.NotFound;

    /// <summary>
    /// The stock status of each active SKU of a visible product. Catalog finds the SKUs, Inventory decides each
    /// status (Workflow.md §5.3: Catalog → Inventory). Display only: never used to decide a reservation (§11.2).
    /// </summary>
    public async Task<Result<ProductStockStatus>> GetVisibleStockStatusAsync(
        string slug, CancellationToken cancellationToken)
    {
        if (await products.GetVisibleActiveSkuIdsAsync(slug, cancellationToken) is not { } skuIds)
        {
            return CatalogErrors.NotFound;
        }

        var statuses = await inventory.GetStockStatusAsync(skuIds, cancellationToken);
        return new ProductStockStatus(skuIds.Select(id => new SkuStockStatus(id, statuses[id])).ToList());
    }

    public async Task<Result<ProductResponse>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await products.GetResponseAsync(id, cancellationToken) is { } product ? product : CatalogErrors.NotFound;

    public async Task<Result<ProductResponse>> CreateAsync(ProductRequest request, CancellationToken cancellationToken)
    {
        if (!await categories.ExistsAsync(request.CategoryId, cancellationToken))
        {
            return CatalogErrors.CategoryNotFound;
        }

        var name = request.Name.Trim();
        var baseSlug = VietnameseText.ToSlug(name);
        var now = UtcClock.UtcNow(timeProvider);
        var product = new Product
        {
            Id = Guid.CreateVersion7(),
            CategoryId = request.CategoryId,
            Name = name,
            NameNormalized = VietnameseText.Normalize(name),
            Slug = CatalogSlugs.PickFree(baseSlug, await products.GetSlugsLikeAsync(baseSlug, cancellationToken)),
            Brand = request.Brand.Trim(),
            Description = request.Description?.Trim() ?? "",
            Specs = SerializeSpecs(request.Specs),
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now,
        };
        products.Add(product);

        try
        {
            await products.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (DatabaseFailures.IsUniqueViolation(exception, ProductConfiguration.SlugUniqueIndex))
        {
            // Another request with the same name took this slug between our check and our insert.
            products.ClearTracked();
            return CatalogErrors.SlugConflict;
        }

        return ProductRepository.ToResponse(product, []);
    }

    /// <summary>Full replace of the editable fields. The slug never changes; the search name follows the name.</summary>
    public async Task<Result<ProductResponse>> UpdateAsync(
        Guid id, ProductRequest request, CancellationToken cancellationToken)
    {
        var product = await products.FindAsync(id, cancellationToken);
        if (product is null)
        {
            return CatalogErrors.NotFound;
        }

        if (!await categories.ExistsAsync(request.CategoryId, cancellationToken))
        {
            return CatalogErrors.CategoryNotFound;
        }

        product.CategoryId = request.CategoryId;
        product.Name = request.Name.Trim();
        product.NameNormalized = VietnameseText.Normalize(product.Name);
        product.Brand = request.Brand.Trim();
        product.Description = request.Description?.Trim() ?? "";
        product.Specs = SerializeSpecs(request.Specs);
        product.IsActive = request.IsActive;
        product.UpdatedAt = UtcClock.UtcNow(timeProvider);
        await products.SaveChangesAsync(cancellationToken);

        // Read back with the SKUs, which this request did not load.
        return await GetAsync(id, cancellationToken);
    }

    public async Task<Result<SkuResponse>> CreateSkuAsync(
        Guid productId, SkuRequest request, CancellationToken cancellationToken)
    {
        var now = UtcClock.UtcNow(timeProvider);
        var sku = new Sku
        {
            Id = Guid.CreateVersion7(),
            ProductId = productId,
            SkuCode = Sku.NormalizeCode(request.SkuCode),
            VariantName = request.VariantName.Trim(),
            Price = request.Price,
            Attributes = SerializeAttributes(request.Attributes),
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now,
        };

        return await ChangeSkuAsync(productId, cancellationToken, () =>
        {
            products.Add(sku);
            return Task.FromResult<Sku?>(sku);
        });
    }

    /// <summary>Full replace of a SKU's editable fields.</summary>
    public async Task<Result<SkuResponse>> UpdateSkuAsync(
        Guid productId, Guid skuId, SkuRequest request, CancellationToken cancellationToken)
    {
        return await ChangeSkuAsync(productId, cancellationToken, async () =>
        {
            var sku = await products.FindSkuAsync(productId, skuId, cancellationToken);
            if (sku is not null)
            {
                sku.SkuCode = Sku.NormalizeCode(request.SkuCode);
                sku.VariantName = request.VariantName.Trim();
                sku.Price = request.Price;
                sku.Attributes = SerializeAttributes(request.Attributes);
                sku.IsActive = request.IsActive;
                sku.UpdatedAt = UtcClock.UtcNow(timeProvider);
            }

            return sku;
        });
    }

    /// <summary>
    /// One transaction for any SKU change: lock the product row, apply the change, save it, then recompute the
    /// product's min price. The lock makes concurrent SKU changes of the same product wait for each other, so each
    /// recompute sees every price committed before it (Workflow.md §6.1).
    /// </summary>
    /// <param name="applyChange">Adds or edits the SKU; returns <c>null</c> if the SKU does not exist.</param>
    private async Task<Result<SkuResponse>> ChangeSkuAsync(
        Guid productId, CancellationToken cancellationToken, Func<Task<Sku?>> applyChange)
    {
        await using var transaction = await products.BeginTransactionAsync(cancellationToken);
        if (!await products.LockProductAsync(productId, cancellationToken))
        {
            return CatalogErrors.NotFound; // disposing the transaction rolls it back
        }

        var sku = await applyChange();
        if (sku is null)
        {
            return CatalogErrors.NotFound;
        }

        try
        {
            await products.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (DatabaseFailures.IsUniqueViolation(exception, SkuConfiguration.SkuCodeUniqueIndex))
        {
            // The unique index is the real guard: it also catches two Admins adding the same code at once.
            // Roll back before anything else, and forget the failed change (Rule.md §3).
            await transaction.RollbackAsync(cancellationToken);
            products.ClearTracked();
            return CatalogErrors.SkuCodeTaken;
        }

        await products.RecomputeMinPriceAsync(productId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ProductRepository.ToResponse(sku);
    }

    // Keys and string values are trimmed like every other text field; the validator has already checked that
    // trimming leaves no two keys equal.
    private static string SerializeAttributes(Dictionary<string, string>? attributes) =>
        JsonSerializer.Serialize((attributes ?? []).ToDictionary(a => a.Key.Trim(), a => a.Value.Trim()));

    private static string SerializeSpecs(Dictionary<string, JsonElement>? specs) =>
        JsonSerializer.Serialize((specs ?? []).ToDictionary(s => s.Key.Trim(), s => TrimString(s.Value)));

    private static JsonElement TrimString(JsonElement value) =>
        value.ValueKind == JsonValueKind.String
            ? JsonSerializer.SerializeToElement(value.GetString()!.Trim()) // a String element never holds null
            : value;
}
