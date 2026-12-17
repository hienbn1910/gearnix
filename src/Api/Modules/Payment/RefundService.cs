using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment;

/// <summary>
/// Returns the money of payments that succeeded for an order that no longer waited for them (Workflow.md §7.9).
/// </summary>
public sealed class RefundService(
    PaymentRepository payments, IPaymentGateway gateway, TimeProvider timeProvider, ILogger<RefundService> logger)
{
    private const int BatchSize = 100;

    /// <summary>
    /// One run of the refund job: tries every payment that has to be refunded, each once. One that fails is
    /// logged and stays <c>RefundRequired</c> for the next run; only an unavailable database ends the run.
    /// </summary>
    public async Task RefundDueAsync(CancellationToken cancellationToken)
    {
        var lastId = Guid.Empty;
        List<DueRefund> batch;
        do
        {
            // Always after the last id, so a refund that failed is not read again in this run.
            batch = await payments.ListDueRefundsAsync(lastId, BatchSize, cancellationToken);
            foreach (var refund in batch)
            {
                await RefundAsync(refund, cancellationToken);
                lastId = refund.PaymentId;
            }
        }
        while (batch.Count == BatchSize);
    }

    private async Task RefundAsync(DueRefund refund, CancellationToken cancellationToken)
    {
        try
        {
            // First the gateway, outside any transaction, then our own record. If the second step does not happen, the
            // next run asks again for the same transaction, which the gateway treats as the same refund. The other way
            // round, the payment would say Refunded although nobody returned the money.
            await gateway.RefundAsync(refund.ProviderTransactionId, refund.Amount, cancellationToken);
            if (await payments.TryMarkRefundedAsync(refund.PaymentId, UtcClock.UtcNow(timeProvider), cancellationToken))
            {
                logger.LogInformation("Payment {PaymentId} for order {OrderId} refunded", refund.PaymentId, refund.OrderId);
            }
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested && !DatabaseFailures.IsUnavailable(exception))
        {
            logger.LogWarning(exception, "Payment {PaymentId} for order {OrderId} could not be refunded; the next run tries again",
                refund.PaymentId, refund.OrderId);
        }
    }
}
