namespace Gearnix.Api.Modules.Payment.Dtos;

/// <summary>What was fixed when the payment started and never changes afterwards.</summary>
public sealed record StartedPayment(Guid OrderId, decimal Amount);
