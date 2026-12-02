using Gearnix.Api.Common.Paging;
using Gearnix.Api.Composition.Dtos;
using Gearnix.Api.Modules.Catalog;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Composition;

/// <summary>
/// The admin stock screens, put together from several modules (ADR 0011). Inventory gives one page; the other modules
/// are asked once for that whole page, never once per row. Read-only: no transaction, no DbContext, no business rules.
/// </summary>
public sealed class StockViewsService(
    IInventoryService inventory, ICatalogService catalog, IIdentityService identity)
{
    public async Task<PagedResponse<StockOverviewItem>> GetStockOverviewAsync(
        StockOverviewFilter filter, PageRequest paging, CancellationToken cancellationToken)
    {
        var page = await inventory.GetStockOverviewAsync(filter, paging, cancellationToken);
        var skus = await catalog.GetSkuSummariesAsync(
            page.Items.Select(s => s.SkuId).Distinct().ToList(), cancellationToken);

        var items = page.Items
            .Select(s =>
            {
                // A stock item's SKU always exists (foreign key; SKUs are never deleted), so a gap is a data bug:
                // fail loudly rather than show an empty name (ADR 0011).
                var sku = skus.GetValueOrDefault(s.SkuId)
                    ?? throw new InvalidOperationException($"Catalog has no SKU {s.SkuId} for a stock item.");
                return new StockOverviewItem(
                    s.SkuId, sku.SkuCode, sku.ProductName, s.WarehouseId, s.WarehouseCode, s.WarehouseIsActive,
                    s.OnHand, s.Reserved, s.Available, s.UpdatedAt);
            })
            .ToList();
        return new PagedResponse<StockOverviewItem>(items, page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<KeysetResponse<StockLedgerItem>> GetLedgerAsync(
        StockLedgerQuery query, CancellationToken cancellationToken)
    {
        // The validator has already required both ids and a decodable cursor (StockLedgerQueryValidator).
        var skuId = query.SkuId ?? throw new ArgumentException("A SKU is required.", nameof(query));
        var warehouseId = query.WarehouseId ?? throw new ArgumentException("A warehouse is required.", nameof(query));
        LedgerCursor? after = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            after = LedgerCursor.TryDecode(query.Cursor, out var cursor)
                ? cursor
                : throw new ArgumentException("The cursor cannot be decoded.", nameof(query));
        }

        var page = await inventory.GetLedgerAsync(skuId, warehouseId, after, query.PageSize, cancellationToken);
        var names = await identity.GetUserNamesAsync(
            page.Items.Select(m => m.CreatedBy).Distinct().ToList(), cancellationToken);

        var items = page.Items
            .Select(m => new StockLedgerItem(
                m.Id, m.Type, m.QuantityDelta, m.OnHandAfter, m.ReferenceType, m.ReferenceId, m.Reason, m.CreatedBy,
                names.GetValueOrDefault(m.CreatedBy), m.CreatedAt))
            .ToList();
        return new KeysetResponse<StockLedgerItem>(items, page.NextCursor);
    }
}
