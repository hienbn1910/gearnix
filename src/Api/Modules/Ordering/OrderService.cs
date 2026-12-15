using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Ordering.Dtos;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// The signed-in Customer's own orders: reading and cancelling them (Workflow.md §8.6, §9). Every lookup includes the
/// customer's id, so an order of someone else is indistinguishable from one that does not exist (problem P5, IDOR).
/// </summary>
public sealed class OrderService(
    OrderRepository orders, IInventoryService inventory, TimeProvider timeProvider, ILogger<OrderService> logger)
{
    public async Task<PagedResponse<OrderSummaryResponse>> ListAsync(
        Guid customerId, PageRequest page, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await orders.ListOwnPageAsync(customerId, page.Page, page.PageSize, cancellationToken);
        return new PagedResponse<OrderSummaryResponse>(items, page.Page, page.PageSize, totalCount);
    }

    public async Task<Result<OrderDetailResponse>> GetAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        await orders.FindOwnDetailAsync(customerId, orderId, cancellationToken) is { } order
            ? order with { ServerNow = UtcClock.UtcNow(timeProvider) }
            : OrderingErrors.NotFound;

    /// <summary>
    /// Cancels an unpaid order and makes its units available again, in one transaction (Workflow.md §8.6). An order past
    /// its payment deadline can still be cancelled until the expiry job reaches it.
    /// </summary>
    public async Task<Result<OrderDetailResponse>> CancelAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken)
    {
        var result = await TransactionRetry.RunAsync(
            token => TryCancelAsync(customerId, orderId, token), cancellationToken);
        if (result.IsSuccess)
        {
            logger.LogInformation("Order {OrderId} cancelled by {UserId}", orderId, customerId);
        }

        return result;
    }

    /// <summary>One attempt, in its own transaction; leaving without a commit rolls it back.</summary>
    private async Task<Result<OrderDetailResponse>> TryCancelAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var transaction = await orders.BeginTransactionAsync(cancellationToken);

        // The conditional update alone decides who may release the units; the status is never read first.
        if (!await orders.TryCancelOwnAsync(customerId, orderId, UtcClock.UtcNow(timeProvider), cancellationToken))
        {
            // Nothing changed; this lookup only chooses the answer.
            return await orders.OwnsAsync(customerId, orderId, cancellationToken)
                ? OrderingErrors.InvalidStatus
                : OrderingErrors.NotFound;
        }

        await inventory.ReleaseAsync(orderId, cancellationToken);

        // Read before the commit: if reading fails, the order is not cancelled either, and the customer can try again.
        var order = await GetAsync(customerId, orderId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return order;
    }
}
