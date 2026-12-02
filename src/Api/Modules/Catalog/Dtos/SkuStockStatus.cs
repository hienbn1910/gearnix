using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Catalog.Dtos;

/// <summary>The stock status of one active SKU. Deliberately no quantity: customers never see one (§7.1).</summary>
public sealed record SkuStockStatus(Guid SkuId, StockStatus Status);
