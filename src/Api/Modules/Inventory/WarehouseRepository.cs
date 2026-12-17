using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>EF Core queries for warehouses; no business rules here.</summary>
public sealed class WarehouseRepository(AppDbContext dbContext)
{
    public async Task<(IReadOnlyList<WarehouseResponse> Items, int TotalCount)> ListPageAsync(
        int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = dbContext.Warehouses.AsNoTracking();
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(w => w.Code) // codes are unique, so the order is stable across pages
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(w => ToResponse(w))
            .ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    public Task<WarehouseResponse?> GetResponseAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Warehouses.AsNoTracking()
            .Where(w => w.Id == id)
            .Select(w => ToResponse(w))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Warehouses.AnyAsync(w => w.Id == id, cancellationToken);

    /// <summary>The ids of the warehouses with these codes, by code, in one query.</summary>
    public async Task<Dictionary<string, Guid>> GetIdsByCodesAsync(
        IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        await dbContext.Warehouses.AsNoTracking()
            .Where(w => codes.Contains(w.Code))
            .ToDictionaryAsync(w => w.Code, w => w.Id, cancellationToken);

    /// <summary>The codes of these warehouses, by id, in one query.</summary>
    public async Task<Dictionary<Guid, string>> GetCodesByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await dbContext.Warehouses.AsNoTracking()
            .Where(w => ids.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Code, cancellationToken);

    /// <summary>Which of these warehouse codes already exist, in one query.</summary>
    public async Task<HashSet<string>> GetExistingCodesAsync(
        IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        (await dbContext.Warehouses.AsNoTracking()
            .Where(w => codes.Contains(w.Code))
            .Select(w => w.Code)
            .ToListAsync(cancellationToken))
        .ToHashSet();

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
