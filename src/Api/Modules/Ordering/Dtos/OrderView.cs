using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// One order in the staff's list as Ordering knows it. The customer and the warehouse are ids only: their names belong to
/// other modules and are added outside this one (ADR 0011).
/// </summary>
/// <param name="ItemCount">The number of order lines.</param>
public sealed record OrderView(
    Guid Id,
    string OrderNumber,
    OrderStatus Status,
    Guid CustomerId,
    Guid WarehouseId,
    int ItemCount,
    decimal Total,
    DateTimeOffset CreatedAt);
