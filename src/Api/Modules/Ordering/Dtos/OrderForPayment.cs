namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>What the Payment module needs to know about an order that can be paid now.</summary>
public sealed record OrderForPayment(Guid Id, decimal Total);
