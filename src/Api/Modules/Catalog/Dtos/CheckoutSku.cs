namespace Gearnix.Api.Modules.Catalog.Dtos;

/// <summary>
/// What the cart and checkout need of a SKU: its names, its current price, and whether it can be ordered.
/// <paramref name="IsOrderable"/> is true only when the SKU and its product are both active (Workflow.md §7.5).
/// </summary>
public sealed record CheckoutSku(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string VariantName,
    string ProductSlug,
    decimal Price,
    bool IsOrderable);
