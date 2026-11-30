namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <param name="ReceiptId">Shared by all of the receipt's stock movements, as their reference id.</param>
public sealed record GoodsReceiptResponse(
    Guid ReceiptId,
    Guid WarehouseId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<GoodsReceiptLineResponse> Lines);
