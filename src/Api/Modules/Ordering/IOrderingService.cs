using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Ordering.Dtos;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>What the Ordering module offers to other modules (Workflow.md §5.2).</summary>
public interface IOrderingService
{
    /// <summary>
    /// The customer's order if it can be paid now. <c>not_found</c> when it does not exist or belongs to someone else;
    /// <c>invalid_status</c> when it is not <c>PendingPayment</c>, or its payment deadline has passed even if the expiry
    /// job has not reached it. The answer can be outdated a moment later: it only decides whether a payment may start.
    /// </summary>
    Task<Result<OrderForPayment>> GetOrderForPaymentAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken);
}
