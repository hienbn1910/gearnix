using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Database work for stock items and the stock ledger; no business rules here.</summary>
public sealed class StockRepository(AppDbContext dbContext)
{
    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        dbContext.Database.BeginTransactionAsync(cancellationToken);

    /// <summary>
    /// Adds <paramref name="quantity"/> to the OnHand of the SKU's stock item in the warehouse, creating the stock item
    /// on the first receipt, in <b>one</b> atomic statement ("upsert"). Returns OnHand right after this change.
    /// <para>
    /// The statement locks the stock item's row until the transaction ends, so a concurrent receipt for the same stock
    /// item waits, then adds on top: no units are lost, and each caller gets its own exact OnHand after value. Two
    /// first receipts racing to create the same stock item are settled by <c>ON CONFLICT</c>, without a unique-index
    /// error. An unknown SKU breaks the stock item's foreign key to skus (23503), which aborts the transaction.
    /// </para>
    /// </summary>
    public async Task<int> AddToOnHandAsync(
        Guid skuId, Guid warehouseId, int quantity, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Interpolated values become SQL parameters (Rule.md §5). ToListAsync, not SingleAsync: EF Core would wrap the
        // statement in a SELECT to apply SingleAsync, and PostgreSQL does not allow INSERT inside a sub-query.
        var onHandAfter = await dbContext.Database.SqlQuery<int>(
            $"""
            INSERT INTO stock_items (id, sku_id, warehouse_id, on_hand, reserved, created_at, updated_at)
            VALUES ({Guid.CreateVersion7()}, {skuId}, {warehouseId}, {quantity}, 0, {now}, {now})
            ON CONFLICT (sku_id, warehouse_id)
            DO UPDATE SET on_hand = stock_items.on_hand + EXCLUDED.on_hand, updated_at = EXCLUDED.updated_at
            RETURNING on_hand AS "Value"
            """).ToListAsync(cancellationToken);
        return onHandAfter.Single();
    }

    /// <summary>Which (SKU, warehouse) pairs already have a stock item, in one query.</summary>
    public async Task<HashSet<(Guid SkuId, Guid WarehouseId)>> GetExistingStockItemsAsync(
        IReadOnlyCollection<Guid> skuIds, IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken) =>
        (await dbContext.StockItems.AsNoTracking()
            .Where(s => skuIds.Contains(s.SkuId) && warehouseIds.Contains(s.WarehouseId))
            .Select(s => new { s.SkuId, s.WarehouseId })
            .ToListAsync(cancellationToken))
        .Select(s => (s.SkuId, s.WarehouseId))
        .ToHashSet();

    /// <summary>Stages a ledger row; it is written by <see cref="SaveChangesAsync"/>.</summary>
    public void AddMovement(StockMovement movement) => dbContext.StockMovements.Add(movement);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>Forgets staged movements after a failed transaction, so nothing tries to save them again.</summary>
    public void ClearTracked() => dbContext.ChangeTracker.Clear();
}
