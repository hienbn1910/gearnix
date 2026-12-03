using Gearnix.Api.Modules.Catalog.Dtos;

namespace Gearnix.Api.Modules.Catalog;

/// <summary>Catalog's read side for the rest of the application (Workflow.md §5.2).</summary>
public sealed class CatalogService(ProductRepository products) : ICatalogService
{
    public async Task<IReadOnlyDictionary<Guid, SkuSummary>> GetSkuSummariesAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken)
    {
        if (skuIds.Count == 0)
        {
            return new Dictionary<Guid, SkuSummary>();
        }

        var summaries = await products.GetSkuSummariesAsync(skuIds, cancellationToken);
        return summaries.ToDictionary(summary => summary.SkuId);
    }

    public async Task<IReadOnlyDictionary<Guid, CheckoutSku>> GetSkusForCheckoutAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken)
    {
        if (skuIds.Count == 0)
        {
            return new Dictionary<Guid, CheckoutSku>();
        }

        var skus = await products.GetSkusForCheckoutAsync(skuIds, cancellationToken);
        return skus.ToDictionary(sku => sku.SkuId);
    }
}
