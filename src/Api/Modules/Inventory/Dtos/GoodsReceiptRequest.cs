namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>Units of one or more SKUs that arrived at one warehouse (GLOSSARY.md: Goods receipt).</summary>
public sealed record GoodsReceiptRequest(Guid WarehouseId, IReadOnlyList<GoodsReceiptLineRequest> Lines);
