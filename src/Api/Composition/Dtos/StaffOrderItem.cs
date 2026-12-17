using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Composition.Dtos;

/// <summary>
/// One row of the staff's order list: Ordering's order with the customer's name and the warehouse code (ADR 0011).
/// </summary>
/// <param name="CustomerName">The account's full name; <c>null</c> when the id is not an account.</param>
/// <param name="ItemCount">The number of order lines.</param>
public sealed record StaffOrderItem(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    string? CustomerName,
    string WarehouseCode,
    int ItemCount,
    decimal Total,
    DateTimeOffset CreatedAt);
