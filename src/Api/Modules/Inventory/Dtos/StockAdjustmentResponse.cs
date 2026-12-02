namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <param name="MovementId">The Adjustment stock movement written to the ledger.</param>
/// <param name="OnHandAfter">The stock item's OnHand right after the adjustment.</param>
public sealed record StockAdjustmentResponse(
    Guid MovementId,
    Guid SkuId,
    Guid WarehouseId,
    int QuantityDelta,
    int OnHandAfter,
    string Reason,
    DateTimeOffset CreatedAt);
