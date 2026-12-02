namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>
/// An Admin correction of one existing stock item's OnHand (GLOSSARY.md: Adjustment). The change is sent, not a new
/// total, so a goods receipt arriving at the same moment is never wiped out.
/// </summary>
/// <param name="QuantityDelta">Positive or negative, never 0.</param>
/// <param name="Reason">Why, e.g. "Stock count" or "Damaged"; stored in the stock ledger.</param>
public sealed record StockAdjustmentRequest(Guid SkuId, Guid WarehouseId, int QuantityDelta, string Reason);
