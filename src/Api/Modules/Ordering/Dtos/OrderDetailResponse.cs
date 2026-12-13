using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// One of the customer's orders (Workflow.md §9). Lines are the checkout snapshot, never today's catalog.
/// <see cref="ServerNow"/> lets the storefront count down to <see cref="ExpiresAt"/> with the server's clock (§12).
/// </summary>
public sealed record OrderDetailResponse(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    decimal Subtotal,
    decimal Total,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset ServerNow,
    string ShippingName,
    string ShippingPhone,
    string ShippingAddress,
    string ShippingCity,
    IReadOnlyList<OrderLineResponse> Lines);
