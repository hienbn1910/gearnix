namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>Create a warehouse. The code is trimmed and upper-cased by the server.</summary>
public sealed record CreateWarehouseRequest(string Code, string Name, string City, bool IsActive = true);
