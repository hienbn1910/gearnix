using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>
/// What other parts of the application may ask Inventory (Workflow.md §5.2).
/// <para>
/// The reservation operations (<see cref="TryReserveAsync"/>, ...) always run inside a transaction the caller opened,
/// because they belong to an order status change that must commit or roll back with them (§5.3: the service that opens
/// a transaction owns it). They throw <see cref="InvalidOperationException"/> when no transaction is open, and never
/// commit or roll back themselves.
/// </para>
/// </summary>
public interface IInventoryService
{
    /// <summary>
    /// Reserves every line of an order in one warehouse (Workflow.md §7.2): lines are reserved in SkuId order, each by
    /// one atomic conditional update, and each gets an Active reservation. Stops at the first line that cannot be
    /// reserved (not enough available units, an inactive warehouse, or no stock item there) and returns its SKU; the
    /// caller must then roll back, which also undoes the lines already reserved.
    /// </summary>
    /// <exception cref="ArgumentException">A SKU appears twice, or a quantity is not positive.</exception>
    Task<ReservationResult> TryReserveAsync(
        Guid orderId, Guid warehouseId, IReadOnlyCollection<ReservationLine> lines, CancellationToken cancellationToken);

    /// <summary>
    /// Gives back the units of every Active reservation of the order (cancellation, expiry): each becomes Released and
    /// its stock item's Reserved goes down. Returns how many reservations were released; 0 when there were none
    /// (already released, committed, or an unknown order), and then nothing changes.
    /// </summary>
    Task<int> ReleaseAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks every Active reservation of the order Committed (payment): the units stay reserved and are no longer
    /// released. Returns how many reservations were committed; 0 when there were none, and then nothing changes.
    /// </summary>
    Task<int> CommitAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the units of every Committed reservation of the order out of the warehouse (shipment, by
    /// <paramref name="actorId"/>): each becomes Shipped, its stock item's OnHand and Reserved go down together, and
    /// one Shipment movement referring to the order is written per reservation. Returns how many reservations were
    /// shipped; 0 when there were none (not committed yet, already shipped, or an unknown order), and then nothing
    /// changes.
    /// </summary>
    Task<int> ShipAsync(Guid orderId, Guid actorId, CancellationToken cancellationToken);

    /// <summary>
    /// The stock status of <b>every</b> given SKU, from the units available in all active warehouses together, in one
    /// query. A SKU no active warehouse holds is <see cref="StockStatus.OutOfStock"/>. For display only: never use it
    /// to decide a reservation (Workflow.md §11.2).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, StockStatus>> GetStockStatusAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);

    /// <summary>
    /// The active warehouses that hold a stock item for <b>every</b> given SKU, in one query, in no particular order:
    /// the only warehouses that could fulfil an order of these SKUs (Workflow.md §7.4). Stock items are never removed,
    /// so a warehouse left out could never fulfil it. Holding a stock item says nothing about the units available: only
    /// <see cref="TryReserveAsync"/> decides that.
    /// </summary>
    Task<IReadOnlyList<CandidateWarehouse>> GetCandidateWarehousesAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);

    /// <summary>The code of each given warehouse, active or not, in one query; unknown ids are missing from the result.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetWarehouseCodesAsync(
        IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken);

    /// <summary>One page of the stock overview: stock items with exact quantities, least available first.</summary>
    Task<PagedResponse<StockItemView>> GetStockOverviewAsync(
        StockOverviewFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// One page (at most <paramref name="pageSize"/> movements) of a stock item's ledger, newest first, starting after
    /// <paramref name="after"/>: the decoded <c>nextCursor</c> of the previous page, or <c>null</c> for the first page.
    /// Unknown ids give an empty page.
    /// </summary>
    Task<KeysetResponse<StockMovementView>> GetLedgerAsync(
        Guid skuId, Guid warehouseId, LedgerCursor? after, int pageSize, CancellationToken cancellationToken);
}
