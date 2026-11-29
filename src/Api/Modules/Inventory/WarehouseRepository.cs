using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>EF Core queries for warehouses; no business rules here.</summary>
public sealed class WarehouseRepository(AppDbContext dbContext)
{
    public Task<WarehouseResponse?> GetResponseAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Warehouses.AsNoTracking()
            .Where(w => w.Id == id)
            .Select(w => ToResponse(w))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>The warehouse, tracked so that changes to it are saved.</summary>
    public Task<Warehouse?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Warehouses.SingleOrDefaultAsync(w => w.Id == id, cancellationToken);

    public void Add(Warehouse warehouse) => dbContext.Warehouses.Add(warehouse);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>Forgets a failed insert, so nothing else in this request tries to save it again.</summary>
    public void ClearTracked() => dbContext.ChangeTracker.Clear();

    public static WarehouseResponse ToResponse(Warehouse w) =>
        new(w.Id, w.Code, w.Name, w.City, w.IsActive, w.CreatedAt, w.UpdatedAt);
}
