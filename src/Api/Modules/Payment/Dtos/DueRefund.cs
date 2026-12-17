namespace Gearnix.Api.Modules.Payment.Dtos;

/// <summary>A <c>RefundRequired</c> payment, with what the gateway needs to return its money.</summary>
public sealed record DueRefund(Guid PaymentId, Guid OrderId, string ProviderTransactionId, decimal Amount);
