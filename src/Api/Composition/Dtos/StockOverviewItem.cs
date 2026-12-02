namespace Gearnix.Api.Composition.Dtos;

/// <summary>
/// One row of the stock overview: Inventory's stock item with Catalog's SKU code and product name (ADR 0011).
/// </summary>
/// <param name="Available">OnHand − Reserved, computed when read and never stored.</param>
public sealed record StockOverviewItem(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    bool WarehouseIsActive,
    int OnHand,
    int Reserved,
    int Available,
    DateTimeOffset UpdatedAt);
