using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory.Dtos;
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

    /// <summary>
    /// Adds <paramref name="quantity"/> to the Reserved of the SKU's stock item in the warehouse, in one atomic
    /// conditional statement (Workflow.md §7.2): it only matches when at least that many units are available and the
    /// warehouse is active. Returns <c>false</c> when nothing matched: not enough units, an inactive warehouse, or no
    /// stock item there. The matched row stays locked until the transaction ends.
    /// </summary>
    public async Task<bool> TryAddToReservedAsync(
        Guid skuId, Guid warehouseId, int quantity, DateTimeOffset now, CancellationToken cancellationToken) =>
        await dbContext.StockItems
            .Where(s => s.SkuId == skuId
                && s.WarehouseId == warehouseId
                && s.OnHand - s.Reserved >= quantity
                && dbContext.Warehouses.Any(w => w.Id == s.WarehouseId && w.IsActive))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(s => s.Reserved, s => s.Reserved + quantity)
                    .SetProperty(s => s.UpdatedAt, now),
                cancellationToken) == 1;

    /// <summary>
    /// Takes <paramref name="quantity"/> off the Reserved of a stock item, in one atomic statement that cannot take
    /// Reserved below 0. Returns <c>false</c> when nothing matched, which only happens if the data is already broken.
    /// </summary>
    public async Task<bool> SubtractFromReservedAsync(
        Guid skuId, Guid warehouseId, int quantity, DateTimeOffset now, CancellationToken cancellationToken) =>
        await dbContext.StockItems
            .Where(s => s.SkuId == skuId && s.WarehouseId == warehouseId && s.Reserved >= quantity)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(s => s.Reserved, s => s.Reserved - quantity)
                    .SetProperty(s => s.UpdatedAt, now),
                cancellationToken) == 1;

    /// <summary>
    /// Takes <paramref name="quantity"/> reserved units out of the warehouse: OnHand and Reserved both go down, in one
    /// atomic statement that cannot take Reserved below 0. Returns OnHand right after the change, or <c>null</c> when
    /// nothing matched, which only happens if the data is already broken. The row stays locked until the transaction
    /// ends, so the caller's ledger row gets the right OnHand after value.
    /// </summary>
    public async Task<int?> RemoveReservedUnitsAsync(
        Guid skuId, Guid warehouseId, int quantity, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // ToListAsync, as in AddToOnHandAsync: EF Core cannot wrap an UPDATE … RETURNING in a sub-query.
        var onHandAfter = await dbContext.Database.SqlQuery<int>(
            $"""
            UPDATE stock_items
            SET on_hand = on_hand - {quantity}, reserved = reserved - {quantity}, updated_at = {now}
            WHERE sku_id = {skuId} AND warehouse_id = {warehouseId} AND reserved >= {quantity}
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

    /// <summary>
    /// Units available (OnHand − Reserved) per SKU over stock items in <b>active</b> warehouses only, in one grouped
    /// query. SKUs with no such stock item are missing from the result.
    /// </summary>
    public async Task<Dictionary<Guid, int>> GetAvailableInActiveWarehousesAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
        await dbContext.StockItems.AsNoTracking()
            .Where(s => skuIds.Contains(s.SkuId))
            .Join(dbContext.Warehouses.Where(w => w.IsActive), s => s.WarehouseId, w => w.Id, (s, _) => s)
            .GroupBy(s => s.SkuId)
            .Select(g => new { SkuId = g.Key, Available = g.Sum(s => s.OnHand - s.Reserved) })
            .ToDictionaryAsync(x => x.SkuId, x => x.Available, cancellationToken);

    /// <summary>
    /// Active warehouses with a stock item for every SKU of <paramref name="skuIds"/>, in one query. A stock item is
    /// unique per (SKU, warehouse), so counting a warehouse's stock items among the SKUs counts distinct SKUs.
    /// </summary>
    public async Task<IReadOnlyList<CandidateWarehouse>> GetWarehousesHoldingEverySkuAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken)
    {
        var distinctSkuIds = skuIds.Distinct().ToList();
        return await dbContext.Warehouses.AsNoTracking()
            .Where(w => w.IsActive
                && dbContext.StockItems.Count(s => s.WarehouseId == w.Id && distinctSkuIds.Contains(s.SkuId))
                    == distinctSkuIds.Count)
            .Select(w => new CandidateWarehouse(w.Id, w.Code, w.City))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// One page of stock items with their warehouse (a join inside Inventory), and the number of matching items.
    /// Ordered by Available ascending, so the items that need goods most come first, then warehouse code and SKU id,
    /// which keep the order stable across pages.
    /// </summary>
    public async Task<(IReadOnlyList<StockItemView> Items, int TotalCount)> ListStockItemsPageAsync(
        Guid? warehouseId, Guid? skuId, int? maxAvailable, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = dbContext.StockItems.AsNoTracking()
            .Join(dbContext.Warehouses, s => s.WarehouseId, w => w.Id, (s, w) => new { Item = s, Warehouse = w });
        if (warehouseId is { } warehouse)
        {
            query = query.Where(x => x.Item.WarehouseId == warehouse);
        }

        if (skuId is { } sku)
        {
            query = query.Where(x => x.Item.SkuId == sku);
        }

        if (maxAvailable is { } max)
        {
            query = query.Where(x => x.Item.OnHand - x.Item.Reserved <= max);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.Item.OnHand - x.Item.Reserved)
            .ThenBy(x => x.Warehouse.Code)
            .ThenBy(x => x.Item.SkuId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new StockItemView(
                x.Item.SkuId, x.Item.WarehouseId, x.Warehouse.Code, x.Warehouse.IsActive, x.Item.OnHand,
                x.Item.Reserved, x.Item.OnHand - x.Item.Reserved, x.Item.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    /// <summary>
    /// Up to <paramref name="take"/> movements of one stock item, newest first, starting after
    /// <paramref name="after"/> when given (keyset pagination). Both the order and the "after" test use
    /// (created_at, id), which the index (sku_id, warehouse_id, created_at, id) serves directly, so a late page costs
    /// the same as the first one. Two movements may share a CreatedAt; the id breaks the tie, so none is skipped.
    /// </summary>
    public async Task<IReadOnlyList<StockMovementView>> GetLedgerPageAsync(
        Guid skuId, Guid warehouseId, LedgerCursor? after, int take, CancellationToken cancellationToken)
    {
        var query = dbContext.StockMovements.AsNoTracking()
            .Where(m => m.SkuId == skuId && m.WarehouseId == warehouseId);
        if (after is { } cursor)
        {
            // A row value comparison: (created_at, id) < (@createdAt, @id).
            query = query.Where(m => EF.Functions.LessThan(
                ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(cursor.CreatedAt, cursor.Id)));
        }

        return await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(take)
            .Select(m => new StockMovementView(
                m.Id, m.Type, m.QuantityDelta, m.OnHandAfter, m.ReferenceType, m.ReferenceId, m.Reason, m.CreatedBy,
                m.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Stages a ledger row; it is written by <see cref="SaveChangesAsync"/>.</summary>
    public void AddMovement(StockMovement movement) => dbContext.StockMovements.Add(movement);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>Forgets staged movements after a failed transaction, so nothing tries to save them again.</summary>
    public void ClearTracked() => dbContext.ChangeTracker.Clear();
}
