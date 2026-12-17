using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>What Warehouse staff do with a paid order (Workflow.md §7.3, §8.5).</summary>
public sealed class OrderFulfilmentService(
    OrderRepository orders,
    IInventoryService inventory,
    TimeProvider timeProvider,
    ILogger<OrderFulfilmentService> logger)
{
    /// <summary>
    /// Ships a paid order: <paramref name="actorId"/> takes its units out of the warehouse. The order, the stock and the
    /// ledger change in one transaction. Returns <c>not_found</c> or <c>invalid_status</c> when nothing was shipped.
    /// </summary>
    public async Task<Result<OrderStatusResponse>> ShipAsync(
        Guid orderId, Guid actorId, CancellationToken cancellationToken)
    {
        var result = await TransactionRetry.RunAsync(
            token => TryShipAsync(orderId, actorId, token), cancellationToken);
        if (result.IsSuccess)
        {
            logger.LogInformation("Order {OrderId} shipped by {UserId}", orderId, actorId);
        }

        return result;
    }

    /// <summary>
    /// Completes a shipped order once it was delivered. One conditional update and no stock effect, so it needs no
    /// transaction of its own. Returns <c>not_found</c> or <c>invalid_status</c> when nothing changed.
    /// </summary>
    public async Task<Result<OrderStatusResponse>> CompleteAsync(
        Guid orderId, Guid actorId, CancellationToken cancellationToken)
    {
        var now = UtcClock.UtcNow(timeProvider);
        if (!await orders.TryCompleteAsync(orderId, now, cancellationToken))
        {
            return await WhyNothingChangedAsync(orderId, cancellationToken);
        }

        logger.LogInformation("Order {OrderId} completed by {UserId}", orderId, actorId);
        return new OrderStatusResponse(orderId, OrderStatus.Completed, now);
    }

    /// <summary>One attempt, in its own transaction; leaving without a commit rolls it back.</summary>
    private async Task<Result<OrderStatusResponse>> TryShipAsync(
        Guid orderId, Guid actorId, CancellationToken cancellationToken)
    {
        // A failed attempt may have left its ledger rows tracked; they must not be saved again.
        orders.ClearTracked();
        await using var transaction = await orders.BeginTransactionAsync(cancellationToken);

        // The conditional update alone decides who may take the units out; the status is never read first.
        var now = UtcClock.UtcNow(timeProvider);
        if (!await orders.TryShipAsync(orderId, now, cancellationToken))
        {
            return await WhyNothingChangedAsync(orderId, cancellationToken);
        }

        if (await inventory.ShipAsync(orderId, actorId, cancellationToken) == 0)
        {
            // Payment commits the reservations together with the order, so this is broken data. Shipping anyway would
            // show an order as shipped that never left the warehouse.
            throw new InvalidOperationException($"Paid order {orderId} has no committed reservations to ship.");
        }

        await transaction.CommitAsync(cancellationToken);
        return new OrderStatusResponse(orderId, OrderStatus.Shipped, now);
    }

    /// <summary>The answer when a conditional update matched no row; it decides nothing about the order.</summary>
    private async Task<Error> WhyNothingChangedAsync(Guid orderId, CancellationToken cancellationToken) =>
        await orders.ExistsAsync(orderId, cancellationToken) ? OrderingErrors.InvalidStatus : OrderingErrors.NotFound;
}
