using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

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

    /// <summary>
    /// Marks the order <c>Paid</c> and commits its reservations, so its units are never released by expiry. Returns
    /// <c>false</c>, and changes nothing, when the order is not <c>PendingPayment</c> any more (or does not exist). The
    /// payment deadline is not checked: while the order is still pending, its units are still reserved.
    /// <para>Runs inside the caller's transaction, because the payment must change together with the order.</para>
    /// </summary>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    Task<bool> MarkPaidAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of every customer's orders in <paramref name="status"/>, for staff only. <c>Paid</c> and <c>Shipped</c>
    /// orders wait for staff, so the oldest comes first; in any other status the newest does.
    /// </summary>
    Task<PagedResponse<OrderView>> GetOrdersAsync(
        OrderStatus status, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Any customer's order with its lines, for staff only; <c>not_found</c> when it does not exist.</summary>
    Task<Result<OrderDetailView>> GetOrderAsync(Guid orderId, CancellationToken cancellationToken);
}
