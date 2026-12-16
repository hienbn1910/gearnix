using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>The fields that decide whether an order can be paid.</summary>
public sealed record OrderPaymentState(OrderStatus Status, decimal Total, DateTimeOffset ExpiresAt);
