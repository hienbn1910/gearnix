using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Database work for reservations and the stock changes they make; no business rules here.</summary>
public sealed class ReservationRepository(AppDbContext dbContext)
{
    /// <summary>Whether the caller has opened a transaction on the shared <see cref="AppDbContext"/>.</summary>
    public bool HasOpenTransaction => dbContext.Database.CurrentTransaction is not null;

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
        // ToListAsync, as in StockRepository: EF Core cannot wrap an UPDATE … RETURNING in a sub-query.
        var onHandAfter = await dbContext.Database.SqlQuery<int>(
            $"""
            UPDATE stock_items
            SET on_hand = on_hand - {quantity}, reserved = reserved - {quantity}, updated_at = {now}
            WHERE sku_id = {skuId} AND warehouse_id = {warehouseId} AND reserved >= {quantity}
            RETURNING on_hand AS "Value"
            """).ToListAsync(cancellationToken);
        return onHandAfter.Count == 0 ? null : onHandAfter[0];
    }

    /// <summary>
    /// Moves every reservation of the order that is in status <paramref name="from"/> to <paramref name="to"/>, in one
    /// conditional statement, and returns how many moved. The status in the WHERE clause decides: of two callers
    /// racing on the same order, the second waits for the first's row locks, then finds nothing left to move.
    /// </summary>
    public Task<int> ChangeStatusAsync(
        Guid orderId, ReservationStatus from, ReservationStatus to, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.StockReservations
            .Where(r => r.OrderId == orderId && r.Status == from)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(r => r.Status, to).SetProperty(r => r.UpdatedAt, now),
                cancellationToken);

    /// <summary>
    /// Like <see cref="ChangeStatusAsync"/>, but returns the units of each reservation that moved, so the caller can
    /// change exactly those stock items. The moved rows stay locked until the transaction ends.
    /// </summary>
    public async Task<IReadOnlyList<ReservedUnits>> ChangeStatusReturningUnitsAsync(
        Guid orderId, ReservationStatus from, ReservationStatus to, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        // ToListAsync, as in StockRepository: EF Core cannot wrap an UPDATE … RETURNING in a sub-query. Statuses are
        // stored as text (StockReservationConfiguration), so they are sent as their names. The snake_case naming
        // convention also maps ReservedUnits, so the returned columns keep their own names.
        await dbContext.Database.SqlQuery<ReservedUnits>(
            $"""
            UPDATE stock_reservations
            SET status = {to.ToString()}, updated_at = {now}
            WHERE order_id = {orderId} AND status = {from.ToString()}
            RETURNING sku_id, warehouse_id, quantity
            """).ToListAsync(cancellationToken);

    /// <summary>Writes new reservations in one round trip.</summary>
    public async Task AddReservationsAsync(
        IReadOnlyCollection<StockReservation> reservations, CancellationToken cancellationToken)
    {
        dbContext.StockReservations.AddRange(reservations);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
