using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// The answer to a checkout, for a new order and for a repeat with the same key alike, with the order's current values
/// (Workflow.md §7.7, §8.1). <paramref name="ServerNow"/> lets the storefront count down to the payment deadline
/// without trusting the device's clock (§7.8).
/// </summary>
public sealed record OrderCreatedResponse(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    decimal Total,
    DateTimeOffset ExpiresAt,
    DateTimeOffset ServerNow);
