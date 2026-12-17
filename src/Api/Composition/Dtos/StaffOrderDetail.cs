using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Composition.Dtos;

/// <summary>The staff's order page: Ordering's order with the customer's name and the warehouse code (ADR 0011).</summary>
/// <param name="CustomerName">The account's full name; <c>null</c> when the id is not an account.</param>
/// <param name="ExpiresAt">The payment deadline.</param>
public sealed record StaffOrderDetail(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    string? CustomerName,
    Guid WarehouseId,
    string WarehouseCode,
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
