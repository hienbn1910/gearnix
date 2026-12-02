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

    /// <summary>
    /// Adds <paramref name="quantityDelta"/> (positive or negative) to the OnHand of an existing stock item, in one
    /// atomic conditional statement: the WHERE clause only matches when OnHand would stay at or above Reserved
    /// (CLAUDE.md invariant 1: never read → check in C# → save). Returns OnHand right after the change, or
    /// <c>null</c> when no row matched: either the stock item does not exist, or the change would go below Reserved.
    /// The matched row stays locked until the transaction ends.
    /// </summary>
    public async Task<int?> TryAdjustOnHandAsync(
        Guid skuId, Guid warehouseId, int quantityDelta, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // ToListAsync, as in AddToOnHandAsync: EF Core cannot wrap an UPDATE … RETURNING in a sub-query.
        var onHandAfter = await dbContext.Database.SqlQuery<int>(
            $"""
            UPDATE stock_items
            SET on_hand = on_hand + {quantityDelta}, updated_at = {now}
            WHERE sku_id = {skuId} AND warehouse_id = {warehouseId} AND on_hand + {quantityDelta} >= reserved
            RETURNING on_hand AS "Value"
            """).ToListAsync(cancellationToken);
        return onHandAfter.Count == 0 ? null : onHandAfter[0];
    }

    public Task<bool> StockItemExistsAsync(Guid skuId, Guid warehouseId, CancellationToken cancellationToken) =>
        dbContext.StockItems.AnyAsync(s => s.SkuId == skuId && s.WarehouseId == warehouseId, cancellationToken);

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
