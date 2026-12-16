namespace Gearnix.Api.Modules.Payment.Dtos;

/// <param name="PaymentUrl">Where to send the customer next: a path on this site.</param>
public sealed record StartPaymentResponse(Guid PaymentId, string PaymentUrl);
