using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Warehouses: Admin management, read access for Warehouse staff (Workflow.md §6.2, §9).</summary>
public sealed class WarehouseService(WarehouseRepository warehouses, TimeProvider timeProvider)
{
    public async Task<Result<WarehouseResponse>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await warehouses.GetResponseAsync(id, cancellationToken) is { } warehouse ? warehouse : InventoryErrors.NotFound;

    public async Task<Result<WarehouseResponse>> CreateAsync(
        CreateWarehouseRequest request, CancellationToken cancellationToken)
    {
        var now = UtcClock.UtcNow(timeProvider);
        var warehouse = new Warehouse
        {
            Id = Guid.CreateVersion7(),
            Code = Warehouse.NormalizeCode(request.Code),
            Name = request.Name.Trim(),
            City = request.City.Trim(),
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now,
        };
        warehouses.Add(warehouse);
        await warehouses.SaveChangesAsync(cancellationToken);
        return WarehouseRepository.ToResponse(warehouse);
    }
}
