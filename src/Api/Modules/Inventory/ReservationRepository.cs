using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>
/// Database work for the stock_reservations table; no business rules here. The stock-item changes reservations make
/// live in <see cref="StockRepository"/>.
/// </summary>
public sealed class ReservationRepository(AppDbContext dbContext)
{
    /// <summary>Whether the caller has opened a transaction on the shared <see cref="AppDbContext"/>.</summary>
    public bool HasOpenTransaction => dbContext.Database.CurrentTransaction is not null;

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
