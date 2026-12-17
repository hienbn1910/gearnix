using System.Collections.Concurrent;
using System.Threading.Channels;

using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment.MockGateway;

/// <summary>
/// The simulated payment provider (GLOSSARY.md: Mock gateway), Development and Demo only. It behaves like an external
/// system (Workflow.md §5.3): it knows only what it is told when a payment starts, never reads the database, and reports
/// payment results only through the webhook. Everything is in memory, so a restart forgets it (accepted, Workflow.md §11.7).
/// </summary>
public sealed class MockPaymentGateway(Channel<QueuedWebhook> queue, TimeProvider timeProvider) : IPaymentGateway
{
    /// <summary>How long a payment is remembered. Far longer than a payment deadline, so late payments can be shown.</summary>
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<Guid, OpenedPayment> _payments = new();

    public string OpenPayment(GatewayPayment payment)
    {
        // Old payments are forgotten here, without a timer. This looks at every payment, which is fine for a mock.
        foreach (var (id, opened) in _payments)
        {
            if (IsForgotten(opened))
            {
                _payments.TryRemove(id, out _);
            }
        }

        _payments[payment.PaymentId] = new OpenedPayment(payment, timeProvider.GetUtcNow());

        // The page is part of the storefront; it reads the amount from the order, hence the order id.
        return $"/mock-payment/{payment.PaymentId}?orderId={payment.OrderId}";
    }

    /// <summary>Always accepts, also for a payment forgotten since: no real money moved, so there is nothing to look up.</summary>
    public Task RefundAsync(string providerTransactionId, decimal amount, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <summary>
    /// Settles the customer's payment (GLOSSARY.md: Settle) and queues its webhook. Only the first call succeeds, also
    /// when several arrive at the same moment.
    /// </summary>
    public Result Settle(Guid customerId, Guid paymentId, PaymentOutcome outcome, bool duplicate, TimeSpan delay)
    {
        if (!_payments.TryGetValue(paymentId, out var opened)
            || opened.Payment.CustomerId != customerId
            || IsForgotten(opened))
        {
            return PaymentErrors.NotFound;
        }

        if (!opened.TrySettle())
        {
            return PaymentErrors.AlreadySettled;
        }

        var payment = opened.Payment;
        var queued = new QueuedWebhook(
            new PaymentWebhook(
                payment.PaymentId, $"MOCK-{Guid.CreateVersion7():N}", payment.OrderId, payment.Amount, outcome),
            delay);
        queue.Writer.TryWrite(queued); // an unbounded channel always accepts
        if (duplicate)
        {
            queue.Writer.TryWrite(queued);
        }

        return Result.Success;
    }

    private bool IsForgotten(OpenedPayment opened) => timeProvider.GetUtcNow() - opened.OpenedAt > Retention;

    private sealed class OpenedPayment(GatewayPayment payment, DateTimeOffset openedAt)
    {
        private int _settled;

        public GatewayPayment Payment { get; } = payment;

        public DateTimeOffset OpenedAt { get; } = openedAt;

        /// <summary>Sets the flag and reads its old value in one step, so exactly one caller gets <c>true</c>.</summary>
        public bool TrySettle() => Interlocked.Exchange(ref _settled, 1) == 0;
    }
}
