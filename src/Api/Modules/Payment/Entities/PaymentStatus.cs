namespace Gearnix.Api.Modules.Payment.Entities;

/// <summary>The status of one payment attempt (Workflow.md §6.4); stored as text.</summary>
public enum PaymentStatus
{
    Pending,
    Succeeded,
    Failed,
    RefundRequired,
    Refunded,
}
