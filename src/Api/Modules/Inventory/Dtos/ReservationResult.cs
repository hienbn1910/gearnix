namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>
/// The outcome of reserving an order's lines in one warehouse: every line reserved, or the first SKU (in SkuId order)
/// that could not be. Not enough stock is an expected outcome, so it is a result, not an exception (Rule.md §7).
/// </summary>
/// <param name="ShortSkuId">The SKU that could not be reserved, or <c>null</c> when every line was.</param>
public sealed record ReservationResult(Guid? ShortSkuId)
{
    public static ReservationResult Reserved { get; } = new((Guid?)null);

    public bool IsReserved => ShortSkuId is null;

    public static ReservationResult Short(Guid skuId) => new(skuId);
}
