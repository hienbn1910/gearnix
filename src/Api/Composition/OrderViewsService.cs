using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Composition.Dtos;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Ordering;
using Gearnix.Api.Modules.Ordering.Dtos;

namespace Gearnix.Api.Composition;

/// <summary>
/// The staff's order screens, put together from several modules (ADR 0011). Ordering gives the orders; the other modules
/// are asked once per request, never once per row. Read-only: no transaction, no DbContext, no business rules.
/// </summary>
public sealed class OrderViewsService(
    IOrderingService ordering, IInventoryService inventory, IIdentityService identity)
{
    public async Task<PagedResponse<StaffOrderItem>> GetOrdersAsync(
        OrderListFilter filter, PageRequest paging, CancellationToken cancellationToken)
    {
        var page = await ordering.GetOrdersAsync(filter.GetStatus(), paging, cancellationToken);
        var names = await identity.GetUserNamesAsync(
            page.Items.Select(o => o.CustomerId).Distinct().ToList(), cancellationToken);
        var warehouseCodes = await inventory.GetWarehouseCodesAsync(
            page.Items.Select(o => o.WarehouseId).Distinct().ToList(), cancellationToken);

        var items = page.Items
            .Select(o => new StaffOrderItem(
                o.Id, o.OrderNumber, o.Status, names.GetValueOrDefault(o.CustomerId),
                CodeOf(warehouseCodes, o.WarehouseId), o.ItemCount, o.Total, o.CreatedAt))
            .ToList();
        return new PagedResponse<StaffOrderItem>(items, page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<Result<StaffOrderDetail>> GetOrderAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await ordering.GetOrderAsync(orderId, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var order = result.Value;
        var names = await identity.GetUserNamesAsync([order.CustomerId], cancellationToken);
        var warehouseCodes = await inventory.GetWarehouseCodesAsync([order.WarehouseId], cancellationToken);
        // Named, because many neighbours have the same type and a swap would still compile.
        return new StaffOrderDetail(
            Id: order.Id,
            OrderNumber: order.OrderNumber,
            Status: order.Status,
            CustomerName: names.GetValueOrDefault(order.CustomerId),
            WarehouseId: order.WarehouseId,
            WarehouseCode: CodeOf(warehouseCodes, order.WarehouseId),
            Subtotal: order.Subtotal,
            Total: order.Total,
            ShippingName: order.ShippingName,
            ShippingPhone: order.ShippingPhone,
            ShippingAddress: order.ShippingAddress,
            ShippingCity: order.ShippingCity,
            CreatedAt: order.CreatedAt,
            ExpiresAt: order.ExpiresAt,
            PaidAt: order.PaidAt,
            ShippedAt: order.ShippedAt,
            CompletedAt: order.CompletedAt,
            CancelledAt: order.CancelledAt,
            ExpiredAt: order.ExpiredAt,
            Lines: order.Lines);
    }

    /// <summary>
    /// Warehouses are never deleted, so a gap is a data bug: fail loudly rather than show an empty code (ADR 0011).
    /// </summary>
    private static string CodeOf(IReadOnlyDictionary<Guid, string> warehouseCodes, Guid warehouseId) =>
        warehouseCodes.GetValueOrDefault(warehouseId)
        ?? throw new InvalidOperationException($"Inventory has no warehouse {warehouseId} for an order.");
}
