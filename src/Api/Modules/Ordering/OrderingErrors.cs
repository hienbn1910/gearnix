using Gearnix.Api.Common.Errors;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Business errors of the Ordering module (Workflow.md §9).</summary>
public static class OrderingErrors
{
    /// <summary>Also for a SKU that cannot be ordered: a hidden item looks exactly like one that does not exist.</summary>
    public static readonly Error NotFound = new(ErrorCodes.NotFound, ErrorKind.NotFound);

    public static readonly Error CartFull = new("cart_full", ErrorKind.Conflict,
        $"A cart holds at most {CartService.MaxLines} different SKUs. Remove one before adding another.");

    public static readonly Error TooManyPendingOrders = new("too_many_pending_orders", ErrorKind.Conflict,
        $"At most {CheckoutService.MaxPendingOrders} unpaid orders at once. Pay or cancel one before ordering again.");

    /// <summary>The order's current status does not allow the requested change (Workflow.md §7.3).</summary>
    public static readonly Error InvalidStatus = new("invalid_status", ErrorKind.Conflict,
        "The order's current status does not allow this action.");

    /// <summary>The idempotency key already belongs to a different checkout request of this customer (§7.7).</summary>
    public static readonly Error IdempotencyKeyReused = new("idempotency_key_reused", ErrorKind.Conflict,
        "This Idempotency-Key was already used for a different checkout request. Use a new key for a new attempt.");

    /// <summary>
    /// Checkout lines whose SKU does not exist or cannot be ordered (an inactive SKU or product, Workflow.md §7.5):
    /// the customer must remove them. Unlike the cart's 404, the ids are listed, because one request names many SKUs.
    /// </summary>
    public static Error SkuUnavailable(IReadOnlyCollection<Guid> skuIds) => new("sku_unavailable", ErrorKind.Conflict,
        "Some SKUs do not exist or can no longer be ordered.",
        new Dictionary<string, object?> { ["skuIds"] = skuIds });

    /// <summary>
    /// No warehouse could supply every line of the order (Workflow.md §7.4, §8.1). <paramref name="skuIds"/> are the
    /// first short SKU of each warehouse tried, without repeats, or every SKU when no warehouse holds them all.
    /// </summary>
    public static Error OutOfStock(IReadOnlyCollection<Guid> skuIds) => new("out_of_stock", ErrorKind.Conflict,
        "No single warehouse has enough units for the whole order.",
        new Dictionary<string, object?> { ["skuIds"] = skuIds });
}
