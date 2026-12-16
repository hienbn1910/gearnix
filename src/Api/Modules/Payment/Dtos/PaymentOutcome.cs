namespace Gearnix.Api.Modules.Payment.Dtos;

/// <summary>What a gateway reports about a payment (Workflow.md §7.9).</summary>
public enum PaymentOutcome
{
    Succeeded,
    Failed,
}
