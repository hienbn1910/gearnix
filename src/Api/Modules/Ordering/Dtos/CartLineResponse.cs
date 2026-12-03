using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// One cart line with its SKU's current data (GLOSSARY.md: Cart line). An unavailable line (its SKU or product was
/// deactivated after it was added) has <paramref name="IsAvailable"/> false and no price, line total or stock status.
/// </summary>
public sealed record CartLineResponse(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string VariantName,
    string ProductSlug,
    decimal? UnitPrice,
    int Quantity,
    decimal? LineTotal,
    bool IsAvailable,
    StockStatus? StockStatus);
