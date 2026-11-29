namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>Fully replace a warehouse's editable fields. The code is not here: it never changes.</summary>
public sealed record UpdateWarehouseRequest(string Name, string City, bool IsActive);
