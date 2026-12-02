using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Inventory's read side for the rest of the application (Workflow.md §5.2).</summary>
public sealed class InventoryService(StockRepository stock) : IInventoryService
{
    public async Task<IReadOnlyDictionary<Guid, StockStatus>> GetStockStatusAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken)
    {
        var available = await stock.GetAvailableInActiveWarehousesAsync(skuIds, cancellationToken);
        // Every id gets an answer: one without stock in an active warehouse has 0 available.
        return skuIds.Distinct().ToDictionary(
            skuId => skuId, skuId => StockStatuses.FromAvailable(available.GetValueOrDefault(skuId)));
    }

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
}
