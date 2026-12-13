using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Ordering.Dtos;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// Reading the signed-in Customer's own orders (Workflow.md §9). Every lookup includes the customer's id, so an order of
/// someone else is indistinguishable from one that does not exist (problem P5, IDOR).
/// </summary>
public sealed class OrderService(OrderRepository orders, TimeProvider timeProvider)
{
    public async Task<Result<OrderDetailResponse>> GetAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        await orders.FindOwnDetailAsync(customerId, orderId, cancellationToken) is { } order
            ? order with { ServerNow = UtcClock.UtcNow(timeProvider) }
            : OrderingErrors.NotFound;
}
