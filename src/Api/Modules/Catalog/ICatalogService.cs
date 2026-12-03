using Gearnix.Api.Modules.Catalog.Dtos;

namespace Gearnix.Api.Modules.Catalog;

/// <summary>
/// What other parts of the application may ask Catalog (Workflow.md §5.2).
/// </summary>
public interface ICatalogService
{
    /// <summary>
    /// The code and product name of each given SKU id, inactive SKUs included, in one query. Unknown ids are missing
    /// from the result.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, SkuSummary>> GetSkuSummariesAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);

    /// <summary>
    /// The current data of each given SKU id, in one query: names, current price, and whether it can be ordered.
    /// Inactive SKUs and SKUs of inactive products are included, flagged as not orderable. Unknown ids are missing
    /// from the result. Used by the cart (W3-01) and checkout (W3-03).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CheckoutSku>> GetSkusForCheckoutAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);
}
