using Gearnix.Api.Modules.Catalog.Dtos;

namespace Gearnix.Api.Modules.Catalog;

/// <summary>
/// What other parts of the application may ask Catalog (Workflow.md §5.2). The checkout read
/// (<c>GetSkusForCheckoutAsync</c>) is added in Week 3.
/// </summary>
public interface ICatalogService
{
    /// <summary>
    /// The code and product name of each given SKU id, inactive SKUs included, in one query. Unknown ids are missing
    /// from the result.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, SkuSummary>> GetSkuSummariesAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);
}
