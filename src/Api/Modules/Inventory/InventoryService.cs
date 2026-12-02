using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Inventory's read side for the rest of the application (Workflow.md §5.2).</summary>
public sealed class InventoryService(StockRepository stock) : IInventoryService
{
    public async Task<PagedResponse<StockItemView>> GetStockOverviewAsync(
        StockOverviewFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var maxAvailable = filter.LowStock == true ? StockThresholds.LowStock : (int?)null;
        var (items, totalCount) = await stock.ListStockItemsPageAsync(
            filter.WarehouseId, filter.SkuId, maxAvailable, page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<StockItemView>(items, page.Page, page.PageSize, totalCount);
    }

    public async Task<KeysetResponse<StockMovementView>> GetLedgerAsync(
        StockLedgerQuery query, CancellationToken cancellationToken)
    {
        if (query.SkuId is not { } skuId || query.WarehouseId is not { } warehouseId)
        {
            throw new ArgumentException("The ledger query needs a SKU and a warehouse.", nameof(query));
        }

        LedgerCursor? after = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            after = LedgerCursor.TryDecode(query.Cursor, out var cursor)
                ? cursor
                : throw new ArgumentException("The ledger cursor cannot be decoded.", nameof(query));
        }

        // One row more than the page shows tells whether another page follows, without a COUNT.
        var rows = await stock.GetLedgerPageAsync(skuId, warehouseId, after, query.PageSize + 1, cancellationToken);
        if (rows.Count <= query.PageSize)
        {
            return new KeysetResponse<StockMovementView>(rows, NextCursor: null);
        }

        var page = rows.Take(query.PageSize).ToList();
        var last = page[^1];
        return new KeysetResponse<StockMovementView>(page, new LedgerCursor(last.CreatedAt, last.Id).Encode());
    }
}
