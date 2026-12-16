namespace Gearnix.Api.Modules.Payment.Entities;

/// <summary>
/// One attempt to pay for an order (GLOSSARY.md: Payment; Workflow.md §6.4), a row of the payments table. An order can
/// have several. The class is not called "Payment" because that is the name of the module's namespace.
/// </summary>
public sealed class PaymentAttempt
{
    /// <summary>The only provider in scope.</summary>
    public const string MockProvider = "Mock";

    public Guid Id { get; init; }

    /// <summary>The order being paid (Ordering module), referenced by id only.</summary>
    public Guid OrderId { get; init; }

    public required string Provider { get; init; }

    /// <summary>The provider's own id for this payment; unknown until the first webhook (W4-02).</summary>
    public string? ProviderTransactionId { get; init; }

    /// <summary>The order total when the payment started.</summary>
    public decimal Amount { get; init; }

    public PaymentStatus Status { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}
