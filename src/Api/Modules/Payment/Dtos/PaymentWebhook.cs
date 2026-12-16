namespace Gearnix.Api.Modules.Payment.Dtos;

/// <summary>The body of a webhook (Workflow.md §7.9).</summary>
/// <param name="PaymentId">The shop's own payment id, echoed back (the merchant reference).</param>
/// <param name="ProviderTransactionId">The gateway's id for the result; the same in a duplicate or a retry.</param>
public sealed record PaymentWebhook(
    Guid PaymentId, string ProviderTransactionId, Guid OrderId, decimal Amount, PaymentOutcome Status);
