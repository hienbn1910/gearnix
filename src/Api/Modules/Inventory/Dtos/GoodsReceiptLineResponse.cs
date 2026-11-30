namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <param name="OnHandAfter">The stock item's OnHand right after this line was received.</param>
public sealed record GoodsReceiptLineResponse(Guid SkuId, int Quantity, int OnHandAfter);
