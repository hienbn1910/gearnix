namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>One order line to reserve: units of one SKU. Each SKU appears at most once per reservation call.</summary>
public sealed record ReservationLine(Guid SkuId, int Quantity);
