using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>The Ordering module's public service (Workflow.md §5.2).</summary>
public sealed class OrderingService(OrderRepository orders, TimeProvider timeProvider) : IOrderingService
{
    public async Task<Result<OrderForPayment>> GetOrderForPaymentAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken)
    {
        if (await orders.FindOwnPaymentStateAsync(customerId, orderId, cancellationToken) is not { } order)
        {
            return OrderingErrors.NotFound;
        }

        return order.Status == OrderStatus.PendingPayment && order.ExpiresAt > UtcClock.UtcNow(timeProvider)
            ? new OrderForPayment(orderId, order.Total)
            : OrderingErrors.InvalidStatus;
    }
}
