using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>The order's status after a staff action, and when it changed.</summary>
public sealed record OrderStatusResponse(Guid Id, OrderStatus Status, DateTimeOffset UpdatedAt);
