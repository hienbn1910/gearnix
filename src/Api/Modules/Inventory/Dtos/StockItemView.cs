namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>
/// One stock item as Inventory knows it, with its warehouse. The SKU is an id only: its code and product name belong
/// to Catalog and are added outside the module (ADR 0011).
/// </summary>
/// <param name="Available">OnHand − Reserved, computed when read and never stored.</param>
public sealed record StockItemView(
    Guid SkuId,
    Guid WarehouseId,
    string WarehouseCode,
    bool WarehouseIsActive,
    int OnHand,
    int Reserved,
    int Available,
    DateTimeOffset UpdatedAt);
