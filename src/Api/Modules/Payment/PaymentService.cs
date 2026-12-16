using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Ordering;
using Gearnix.Api.Modules.Payment.Dtos;
using Gearnix.Api.Modules.Payment.Entities;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Starts payments for the signed-in Customer's own orders (Workflow.md §7.9).</summary>
public sealed class PaymentService(
    IOrderingService ordering,
    PaymentRepository payments,
    TimeProvider timeProvider,
    ILogger<PaymentService> logger,
    IPaymentGateway? gateway = null) // not registered outside Development and Demo
{
    /// <summary>
    /// Creates a new <see cref="PaymentStatus.Pending"/> payment for the order total and returns its payment page.
    /// Every call is a new attempt. An order that is cancelled in the middle of this does no harm: a payment changes
    /// nothing until its webhook arrives, and that is checked against the order's status again (W4-02).
    /// </summary>
    public async Task<Result<StartPaymentResponse>> StartAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken)
    {
        if (gateway is null)
        {
            return PaymentErrors.GatewayUnavailable;
        }

        var order = await ordering.GetOrderForPaymentAsync(customerId, orderId, cancellationToken);
        if (!order.IsSuccess)
        {
            return order.Error;
        }

        var now = UtcClock.UtcNow(timeProvider);
        var payment = new PaymentAttempt
        {
            Id = Guid.CreateVersion7(now),
            OrderId = orderId,
            Provider = PaymentAttempt.MockProvider,
            Amount = order.Value.Total,
            Status = PaymentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await payments.AddAsync(payment, cancellationToken);

        // Only after the payment is stored: the gateway must never report on a payment the shop does not know.
        var url = gateway.OpenPayment(new GatewayPayment(payment.Id, orderId, payment.Amount, customerId));
        logger.LogInformation(
            "Payment {PaymentId} started for order {OrderId} by {UserId}", payment.Id, orderId, customerId);
        return new StartPaymentResponse(payment.Id, url);
    }
}
