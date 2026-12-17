using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment;

/// <summary>
/// The payment provider as the shop sees it. The result of a payment comes back only through the webhook (Workflow.md §5.3, §7.9).
/// </summary>
public interface IPaymentGateway
{
    /// <summary>Hands a new payment to the gateway and returns the URL of its payment page.</summary>
    string OpenPayment(GatewayPayment payment);

    /// <summary>
    /// Returns the money of a successful payment; throws when the gateway does not confirm it. Asking again for the same
    /// transaction is safe: the gateway treats it as the same refund.
    /// </summary>
    Task RefundAsync(string providerTransactionId, decimal amount, CancellationToken cancellationToken);
}
