using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment.MockGateway;

/// <summary>The simulated payment provider (GLOSSARY.md: Mock gateway), Development and Demo only.</summary>
public sealed class MockPaymentGateway : IPaymentGateway
{
    // The page is part of the storefront; it reads the amount from the order, hence the order id.
    public string OpenPayment(GatewayPayment payment) =>
        $"/mock-payment/{payment.PaymentId}?orderId={payment.OrderId}";
}
