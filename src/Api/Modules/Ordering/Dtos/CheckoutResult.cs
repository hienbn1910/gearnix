namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// A successful checkout: the order, and whether this request created it (<c>201</c>) or repeated an earlier one with
/// the same idempotency key (<c>200</c>, Workflow.md §7.7).
/// </summary>
public sealed record CheckoutResult(OrderCreatedResponse Order, bool IsNew);
