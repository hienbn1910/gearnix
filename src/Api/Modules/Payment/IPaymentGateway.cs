using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment;

/// <summary>
/// The payment provider as the shop sees it. Results come back only through the webhook (Workflow.md §5.3, §7.9).
/// </summary>
public interface IPaymentGateway
{
    /// <summary>Hands a new payment to the gateway and returns the URL of its payment page.</summary>
    string OpenPayment(GatewayPayment payment);
}
