namespace Gearnix.Api.Modules.Payment.Dtos;

/// <summary>What the gateway is told about a payment when it starts; it has no other way to find out.</summary>
public sealed record GatewayPayment(Guid PaymentId, Guid OrderId, decimal Amount, Guid CustomerId);
