using Gearnix.Api.Common.Paging;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Inventory's public service for the rest of the application (Workflow.md §5.2).</summary>
public sealed class InventoryService(
    StockRepository stock,
    ReservationRepository reservations,
    WarehouseRepository warehouses,
    TimeProvider timeProvider,
    ILogger<InventoryService> logger) : IInventoryService
{
    public async Task<ReservationResult> TryReserveAsync(
        Guid orderId, Guid warehouseId, IReadOnlyCollection<ReservationLine> lines,
        CancellationToken cancellationToken)
    {
        RequireCallersTransaction();
        if (lines.Any(line => line.Quantity <= 0))
        {
            throw new ArgumentException("Every quantity must be positive.", nameof(lines));
        }

        if (lines.DistinctBy(line => line.SkuId).Count() != lines.Count)
        {
            throw new ArgumentException("A SKU may appear only once.", nameof(lines));
        }

        var now = UtcClock.UtcNow(timeProvider);

        // Always in SkuId order, whatever order the caller used: two orders with common SKUs then lock their stock
        // items in the same order, so neither can hold a row the other waits for (no deadlock, §7.2).
        foreach (var line in lines.OrderBy(l => l.SkuId))
        {
            if (!await stock.TryAddToReservedAsync(
                    line.SkuId, warehouseId, line.Quantity, now, cancellationToken))
            {
                return ReservationResult.Short(line.SkuId);
            }
        }

        await reservations.AddReservationsAsync(
            lines.Select(line => new StockReservation
            {
                Id = Guid.CreateVersion7(),
                OrderId = orderId,
                SkuId = line.SkuId,
                WarehouseId = warehouseId,
                Quantity = line.Quantity,
                Status = ReservationStatus.Active,
                CreatedAt = now,
                UpdatedAt = now,
            }).ToList(),
            cancellationToken);
        return ReservationResult.Reserved;
    }

    public async Task<int> ReleaseAsync(Guid orderId, CancellationToken cancellationToken)
    {
        RequireCallersTransaction();
        var now = UtcClock.UtcNow(timeProvider);

        // The status change decides which reservations give units back: only Active ones, each exactly once.
        var released = await reservations.ChangeStatusReturningUnitsAsync(
            orderId, ReservationStatus.Active, ReservationStatus.Released, now, cancellationToken);

        // Stock items in SkuId order, like TryReserveAsync, so the two never lock them in opposite orders.
        foreach (var units in released.OrderBy(u => u.SkuId))
        {
            if (!await stock.SubtractFromReservedAsync(
                    units.SkuId, units.WarehouseId, units.Quantity, now, cancellationToken))
            {
                throw ReservedBelowReservation(units);
            }
        }

        return released.Count;
    }

    public Task<int> CommitAsync(Guid orderId, CancellationToken cancellationToken)
    {
        RequireCallersTransaction();
        // No stock change: the units stay reserved, they are only no longer released by expiry.
        return reservations.ChangeStatusAsync(
            orderId, ReservationStatus.Active, ReservationStatus.Committed, UtcClock.UtcNow(timeProvider),
            cancellationToken);
    }

    public async Task<int> ShipAsync(Guid orderId, Guid actorId, CancellationToken cancellationToken)
    {
        RequireCallersTransaction();
        var now = UtcClock.UtcNow(timeProvider);

        // As in ReleaseAsync: the status change decides which reservations ship (only Committed ones, exactly once),
        // then their stock items change in SkuId order.
        var shipped = await reservations.ChangeStatusReturningUnitsAsync(
            orderId, ReservationStatus.Committed, ReservationStatus.Shipped, now, cancellationToken);
        foreach (var units in shipped.OrderBy(u => u.SkuId))
        {
            var onHandAfter = await stock.RemoveReservedUnitsAsync(
                units.SkuId, units.WarehouseId, units.Quantity, now, cancellationToken)
                ?? throw ReservedBelowReservation(units);

            // Every OnHand change writes a ledger row in the same transaction (CLAUDE.md invariant 3). Its time is taken
            // after the update locked the stock item, so ledger order matches OnHandAfter order (as for goods receipts).
            stock.AddMovement(new StockMovement
            {
                Id = Guid.CreateVersion7(),
                SkuId = units.SkuId,
                WarehouseId = units.WarehouseId,
                Type = StockMovementType.Shipment,
                QuantityDelta = -units.Quantity,
                OnHandAfter = onHandAfter,
                ReferenceType = StockMovement.OrderReference,
                ReferenceId = orderId,
                CreatedBy = actorId,
                CreatedAt = UtcClock.UtcNow(timeProvider),
            });
        }

        await stock.SaveChangesAsync(cancellationToken);
        if (shipped.Count > 0)
        {
            logger.LogInformation(
                "Stock shipped for order {OrderId}: {ReservationCount} reservations by {UserId}",
                orderId, shipped.Count, actorId);
        }

        return shipped.Count;
    }

    public async Task<IReadOnlyDictionary<Guid, StockStatus>> GetStockStatusAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken)
    {
        var available = await stock.GetAvailableInActiveWarehousesAsync(skuIds, cancellationToken);
        // Every id gets an answer: one without stock in an active warehouse has 0 available.
        return skuIds.Distinct().ToDictionary(
            skuId => skuId, skuId => StockStatuses.FromAvailable(available.GetValueOrDefault(skuId)));
    }

    public Task<IReadOnlyList<CandidateWarehouse>> GetCandidateWarehousesAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
        stock.GetWarehousesHoldingEverySkuAsync(skuIds, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> GetWarehouseCodesAsync(
        IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken) =>
        warehouseIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await warehouses.GetCodesByIdsAsync(warehouseIds, cancellationToken);

    public async Task<PagedResponse<StockItemView>> GetStockOverviewAsync(
        StockOverviewFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var maxAvailable = filter.LowStock == true ? StockThresholds.LowStockMaxAvailable : (int?)null;
        var (items, totalCount) = await stock.ListStockItemsPageAsync(
            filter.WarehouseId, filter.SkuId, maxAvailable, page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<StockItemView>(items, page.Page, page.PageSize, totalCount);
    }

    public async Task<KeysetResponse<StockMovementView>> GetLedgerAsync(
        Guid skuId, Guid warehouseId, LedgerCursor? after, int pageSize, CancellationToken cancellationToken)
    {
        // One row more than the page shows tells whether another page follows, without a COUNT.
        var rows = await stock.GetLedgerPageAsync(skuId, warehouseId, after, pageSize + 1, cancellationToken);
        if (rows.Count <= pageSize)
        {
            return new KeysetResponse<StockMovementView>(rows, NextCursor: null);
        }

        var page = rows.Take(pageSize).ToList();
        var last = page[^1];
        return new KeysetResponse<StockMovementView>(page, new LedgerCursor(last.CreatedAt, last.Id).Encode());
    }

    /// <summary>
    /// A stock item holds fewer reserved units than a reservation on it: the data is already broken, so the caller's
    /// transaction must fail rather than take Reserved below 0.
    /// </summary>
    private static InvalidOperationException ReservedBelowReservation(ReservedUnits units) =>
        new($"Stock item {units.SkuId}@{units.WarehouseId} holds fewer reserved units than its reservation.");

    /// <summary>
    /// A stock change must commit or roll back with the order change it belongs to, so the caller owns the transaction
    /// (Workflow.md §5.3). Without one, each statement would commit on its own: a failed line could leave earlier lines
    /// reserved. That is a programming error, not a business outcome, hence an exception.
    /// </summary>
    private void RequireCallersTransaction()
    {
        if (!reservations.HasOpenTransaction)
        {
            throw new InvalidOperationException(
                "Reservation operations run inside the caller's transaction; open one before calling.");
        }
    }
}
