using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>One entry of the customer's order list; <see cref="ItemCount"/> is the number of order lines.</summary>
public sealed record OrderSummaryResponse(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    decimal Total,
    int ItemCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);
