using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data.Configurations;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Warehouses: Admin management, read access for Warehouse staff (Workflow.md §6.2, §9).</summary>
public sealed class WarehouseService(WarehouseRepository warehouses, TimeProvider timeProvider)
{
    public async Task<PagedResponse<WarehouseResponse>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await warehouses.ListPageAsync(page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<WarehouseResponse>(items, page.Page, page.PageSize, totalCount);
    }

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

    /// <summary>
    /// Full replace of name, city and active flag; the code never changes. A warehouse can be deactivated at any
    /// time, even while it holds stock. Two Admins editing at once: the last save wins.
    /// </summary>
    public async Task<Result<WarehouseResponse>> UpdateAsync(
        Guid id, UpdateWarehouseRequest request, CancellationToken cancellationToken)
    {
        var warehouse = await warehouses.FindAsync(id, cancellationToken);
        if (warehouse is null)
        {
            return InventoryErrors.NotFound;
        }

        warehouse.Name = request.Name.Trim();
        warehouse.City = request.City.Trim();
        warehouse.IsActive = request.IsActive;
        warehouse.UpdatedAt = UtcClock.UtcNow(timeProvider);
        await warehouses.SaveChangesAsync(cancellationToken);
        return WarehouseRepository.ToResponse(warehouse);
    }
}
