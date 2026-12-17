using Gearnix.Api.Common.Time;
using Gearnix.Api.Data;
using Gearnix.Api.Modules.Inventory;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Expires unpaid orders past their payment deadline (Workflow.md §7.8, §8.3).</summary>
public sealed class OrderExpiryService(OrderRepository orders, IInventoryService inventory, TimeProvider timeProvider)
{
    private const int BatchSize = 100;

    /// <summary>One run of the expiry job; returns how many orders expired.</summary>
    public async Task<int> ExpireOverdueAsync(CancellationToken cancellationToken)
    {
        var expired = 0;
        foreach (var orderId in await orders.ListOverdueIdsAsync(UtcClock.UtcNow(timeProvider), BatchSize, cancellationToken))
        {
            if (await TransactionRetry.RunAsync(token => TryExpireAsync(orderId, token), cancellationToken))
            {
                expired++;
            }
        }

        return expired;
    }

    private async Task<bool> TryExpireAsync(Guid orderId, CancellationToken cancellationToken)
    {
        await using var transaction = await orders.BeginTransactionAsync(cancellationToken);
        if (!await orders.TryExpireAsync(orderId, UtcClock.UtcNow(timeProvider), cancellationToken))
        {
            return false;
        }

        await inventory.ReleaseAsync(orderId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
