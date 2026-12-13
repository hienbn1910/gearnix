namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>One line the customer confirmed at checkout: a SKU and how many units (1–5).</summary>
public sealed record CreateOrderItem(Guid SkuId, int Quantity);
