using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>The Ordering module's public service (Workflow.md §5.2).</summary>
public sealed class OrderingService(
    OrderRepository orders, IInventoryService inventory, TimeProvider timeProvider) : IOrderingService
{
    public async Task<Result<OrderForPayment>> GetOrderForPaymentAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken)
    {
        if (await orders.FindOwnPaymentStateAsync(customerId, orderId, cancellationToken) is not { } order)
        {
            return OrderingErrors.NotFound;
        }

        return order.Status == OrderStatus.PendingPayment && order.ExpiresAt > UtcClock.UtcNow(timeProvider)
            ? new OrderForPayment(order.Total)
            : OrderingErrors.InvalidStatus;
    }

    public async Task<bool> MarkPaidAsync(Guid orderId, CancellationToken cancellationToken)
    {
        if (!orders.HasOpenTransaction)
        {
            throw new InvalidOperationException("An order is marked paid inside the caller's transaction; open one first.");
        }

        // The conditional update alone decides; the status is never read first.
        if (!await orders.TryMarkPaidAsync(orderId, UtcClock.UtcNow(timeProvider), cancellationToken))
        {
            return false;
        }

        await inventory.CommitAsync(orderId, cancellationToken);
        return true;
    }

    public async Task<PagedResponse<OrderView>> GetOrdersAsync(
        OrderStatus status, PageRequest page, CancellationToken cancellationToken)
    {
        var waitsForStaff = status is OrderStatus.Paid or OrderStatus.Shipped;
        var (items, totalCount) = await orders.ListPageAsync(
            status, oldestFirst: waitsForStaff, page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<OrderView>(items, page.Page, page.PageSize, totalCount);
    }

    public async Task<Result<OrderDetailView>> GetOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        await orders.FindDetailAsync(orderId, cancellationToken) is { } order ? order : OrderingErrors.NotFound;
}
