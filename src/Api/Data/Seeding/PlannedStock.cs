namespace Gearnix.Api.Data.Seeding;

/// <summary>Seeded stock for one SKU in one warehouse, by code.</summary>
public sealed record PlannedStock(string SkuCode, string WarehouseCode, int Quantity);
