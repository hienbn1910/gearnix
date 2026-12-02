using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>
/// What other parts of the application may ask Inventory (Workflow.md §5.2). Reservations (Week 3) and stock status
/// (W2-06) are added here when their tasks arrive.
/// </summary>
public interface IInventoryService
{
    /// <summary>
    /// The stock status of <b>every</b> given SKU, from the units available in all active warehouses together, in one
    /// query. A SKU no active warehouse holds is <see cref="StockStatus.OutOfStock"/>. For display only: never use it
    /// to decide a reservation (Workflow.md §11.2).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, StockStatus>> GetStockStatusAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);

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
