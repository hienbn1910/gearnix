namespace Gearnix.Api.Modules.Catalog.Dtos;

/// <summary>
/// A SKU as the staff screens pick it. Inactive SKUs and products are included, because goods can still be received
/// for them; deliberately no price, which Warehouse staff do not need.
/// </summary>
public sealed record SkuLookupItem(
    Guid SkuId, string SkuCode, string ProductName, string VariantName, bool SkuIsActive, bool ProductIsActive);
