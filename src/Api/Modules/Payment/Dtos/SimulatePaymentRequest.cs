namespace Gearnix.Api.Modules.Payment.Dtos;

/// <summary>How the mock gateway should settle a payment (Workflow.md §7.9).</summary>
/// <param name="Outcome">Required; nullable so that leaving it out is a validation error, not a silent success.</param>
/// <param name="Duplicate">Sends the same webhook twice.</param>
/// <param name="DelaySeconds">How long the gateway waits before sending the webhook, 0–300.</param>
public sealed record SimulatePaymentRequest(PaymentOutcome? Outcome, bool Duplicate = false, int DelaySeconds = 0);
