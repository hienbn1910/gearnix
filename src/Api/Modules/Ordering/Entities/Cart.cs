namespace Gearnix.Api.Modules.Ordering.Entities;

/// <summary>
/// A signed-in Customer's list of SKUs before checkout (GLOSSARY.md: Cart; Workflow.md §6.3, §7.6). One per Customer,
/// created by the first item put into it and kept until checkout. It never reserves stock and stores no prices.
/// </summary>
public sealed class Cart
{
    public Guid Id { get; init; }

    /// <summary>The owner (Identity module), referenced by id only; unique, so a Customer has at most one cart.</summary>
    public Guid CustomerId { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}
