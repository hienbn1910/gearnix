namespace Gearnix.Api.Modules.Inventory.Seeding;

/// <summary>Seeded stock for one SKU in one warehouse, by id.</summary>
public sealed record StockSeedLine(Guid SkuId, Guid WarehouseId, int Quantity);
