using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// One order for staff, as Ordering knows it: what to pack, where to send it and when each status change happened. The
/// customer and the warehouse are ids only, as in <see cref="OrderView"/>. Lines are the checkout snapshot.
/// </summary>
public sealed record OrderDetailView(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    Guid CustomerId,
    Guid WarehouseId,
    decimal Subtotal,
    decimal Total,
    string ShippingName,
    string ShippingPhone,
    string ShippingAddress,
    string ShippingCity,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? ExpiredAt,
    IReadOnlyList<OrderLineResponse> Lines);
