namespace Gearnix.Api.Modules.Inventory.Seeding;

/// <summary>
/// Planned initial stock for one SKU in one warehouse: the SKU by id (passed in by the seed command, ADR 0010), the
/// warehouse by its code.
/// </summary>
public sealed record StockSeedPlanLine(Guid SkuId, string WarehouseCode, int Quantity);
