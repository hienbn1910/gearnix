using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>
/// What other parts of the application may ask Inventory (Workflow.md §5.2). Reservations (Week 3) and stock status
/// (W2-06) are added here when their tasks arrive.
/// </summary>
public interface IInventoryService
{
    /// <summary>One page of the stock overview: stock items with exact quantities, least available first.</summary>
    Task<PagedResponse<StockItemView>> GetStockOverviewAsync(
        StockOverviewFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// One page of a stock item's ledger, newest first. The query must already be valid
    /// (<see cref="Validators.StockLedgerQueryValidator"/>): both ids present and the cursor decodable.
    /// </summary>
    Task<KeysetResponse<StockMovementView>> GetLedgerAsync(StockLedgerQuery query, CancellationToken cancellationToken);
}
