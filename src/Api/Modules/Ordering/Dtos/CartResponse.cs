namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// The whole cart, not paginated: it holds at most 20 lines (Workflow.md §7.6, §9). <paramref name="Total"/> is the sum
/// of the available lines' totals at current prices; 0 for an empty cart.
/// </summary>
public sealed record CartResponse(IReadOnlyList<CartLineResponse> Items, decimal Total)
{
    public static CartResponse Empty { get; } = new([], 0m);
}
