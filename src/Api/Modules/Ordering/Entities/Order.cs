namespace Gearnix.Api.Modules.Ordering.Entities;

/// <summary>
/// A customer's order (GLOSSARY.md: Order; Workflow.md §6.3), fulfilled entirely from one warehouse. Created by
/// checkout in <see cref="OrderStatus.PendingPayment"/>; later status changes are conditional updates on the current
/// status (Workflow.md §7.3), so properties are init-only.
/// </summary>
public sealed class Order
{
    public Guid Id { get; init; }

    /// <summary>Human-readable and unique, e.g. <c>GN-20261213-000123</c> (Workflow.md §6.6).</summary>
    public required string OrderNumber { get; init; }

    /// <summary>The owner (Identity module), referenced by id only.</summary>
    public Guid CustomerId { get; init; }

    public OrderStatus Status { get; init; }

    /// <summary>The warehouse that fulfils the whole order (Inventory module), referenced by id only.</summary>
    public Guid WarehouseId { get; init; }

    public decimal Subtotal { get; init; }

    /// <summary>Equal to <see cref="Subtotal"/>: no shipping fees or discounts are in scope.</summary>
    public decimal Total { get; init; }

    /// <summary>The client's UUID for this checkout attempt, lower case; unique per customer (Workflow.md §7.7).</summary>
    public required string IdempotencyKey { get; init; }

    /// <summary>SHA-256 (hex) of the normalized checkout request; tells a repeat from a reused key.</summary>
    public required string RequestHash { get; init; }

    public required string ShippingName { get; init; }

    public required string ShippingPhone { get; init; }

    public required string ShippingAddress { get; init; }

    public required string ShippingCity { get; init; }

    /// <summary>The payment deadline: after it an unpaid order becomes <see cref="OrderStatus.Expired"/>.</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? PaidAt { get; init; }

    public DateTimeOffset? ShippedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }

    public DateTimeOffset? CancelledAt { get; init; }

    public DateTimeOffset? ExpiredAt { get; init; }
}
