namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// The body of <c>POST /api/orders</c> (Workflow.md §9). It carries the lines the customer confirmed, not a reference
/// to the cart: after a successful checkout the cart no longer holds them, so a retry with the same idempotency key must
/// still describe the same order (§7.7). There are no prices: the server always uses the current ones (§7.5).
/// </summary>
public sealed record CreateOrderRequest(
    IReadOnlyList<CreateOrderItem> Items,
    string ShippingName,
    string ShippingPhone,
    string ShippingAddress,
    string ShippingCity);
