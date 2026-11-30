namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>One SKU and the quantity of it received (GLOSSARY.md: Receipt line).</summary>
public sealed record GoodsReceiptLineRequest(Guid SkuId, int Quantity);
