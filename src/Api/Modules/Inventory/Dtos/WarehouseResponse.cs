namespace Gearnix.Api.Modules.Inventory.Dtos;

public sealed record WarehouseResponse(
    Guid Id,
    string Code,
    string Name,
    string City,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
