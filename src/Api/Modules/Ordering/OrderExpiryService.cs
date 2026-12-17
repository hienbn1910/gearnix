using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Expires unpaid orders past their payment deadline (Workflow.md §7.8, §8.3).</summary>
public sealed class OrderExpiryService(
    OrderRepository orders, IInventoryService inventory, TimeProvider timeProvider, ILogger<OrderExpiryService> logger)
{
    private const int BatchSize = 100;

    /// <summary>
    /// One run of the expiry job: tries every order that is overdue now, each once, and returns how many expired. An order
    /// that fails is logged and left for the next run; only an unavailable database ends the run.
    /// </summary>
    public async Task<int> ExpireOverdueAsync(CancellationToken cancellationToken)
    {
        var now = UtcClock.UtcNow(timeProvider);
        var expired = 0;
        var lastId = Guid.Empty;
        List<Guid> batch;
        try
        {
            do
            {
                // Always after the last id, so an order that failed is not read again in this run.
                batch = await orders.ListOverdueIdsAsync(now, lastId, BatchSize, cancellationToken);
                foreach (var orderId in batch)
                {
                    // One transaction per order on purpose (Workflow.md §7.8): short locks, and nothing half done on shutdown.
                    expired += await TryExpireAsync(orderId, cancellationToken) ? 1 : 0;
                    lastId = orderId;
                }
            }
            while (batch.Count == BatchSize);
        }
        finally
        {
            // Also when the run is cut short: the orders expired so far are committed.
            if (expired > 0)
            {
                logger.LogInformation("{OrderCount} overdue orders expired", expired);
            }
        }

        return expired;
    }

    private async Task<bool> TryExpireAsync(Guid orderId, CancellationToken cancellationToken)
    {
        try
        {
            return await TransactionRetry.RunAsync(token => ExpireInTransactionAsync(orderId, token), cancellationToken);
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested && !DatabaseFailures.IsUnavailable(exception))
        {
            logger.LogError(exception, "Order {OrderId} could not be expired; the next run tries again", orderId);
            return false;
        }
    }

    /// <summary>One attempt, in its own transaction; leaving without a commit rolls it back.</summary>
    private async Task<bool> ExpireInTransactionAsync(Guid orderId, CancellationToken cancellationToken)
    {
        await using var transaction = await orders.BeginTransactionAsync(cancellationToken);

        // The conditional update alone decides who may release the units: the order may have been paid or cancelled since
        // its id was read.
        if (!await orders.TryExpireAsync(orderId, UtcClock.UtcNow(timeProvider), cancellationToken))
        {
            return false;
        }

        await inventory.ReleaseAsync(orderId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
