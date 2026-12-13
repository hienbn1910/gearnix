using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>An order found by its idempotency key: what a repeated checkout needs to answer (Workflow.md §7.7).</summary>
public sealed record ExistingOrder(
    Guid Id, string OrderNumber, OrderStatus Status, decimal Total, DateTimeOffset ExpiresAt, string RequestHash);
