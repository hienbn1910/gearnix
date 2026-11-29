using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data.Configurations;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;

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

        // No "does this code exist?" query first: two requests could both pass it. The unique index decides, and
        // SaveChanges runs in its own transaction, which PostgreSQL has already rolled back when the insert fails.
        try
        {
            await warehouses.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (DatabaseFailures.IsUniqueViolation(exception, WarehouseConfiguration.CodeUniqueIndex))
        {
            warehouses.ClearTracked();
            return InventoryErrors.WarehouseCodeTaken;
        }

        return WarehouseRepository.ToResponse(warehouse);
    }
}
