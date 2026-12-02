namespace Gearnix.Api.Modules.Catalog.Dtos;

/// <summary>The stock status of each active SKU of a visible product, cheapest SKU first, like the product page.</summary>
public sealed record ProductStockStatus(IReadOnlyList<SkuStockStatus> Items);
