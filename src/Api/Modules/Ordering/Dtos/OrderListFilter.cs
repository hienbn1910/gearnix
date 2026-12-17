using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Dtos;

/// <summary>
/// Which orders the staff's order list shows, bound from the query string (Workflow.md §9). The status is required: every
/// request then uses the (status, created_at) index.
/// </summary>
public sealed class OrderListFilter
{
    private static readonly Dictionary<string, OrderStatus> StatusByName =
        Enum.GetValues<OrderStatus>().ToDictionary(status => status.ToString(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The name of an <see cref="OrderStatus"/>, e.g. <c>Paid</c>. Bound as text: MVC's enum binding would also accept
    /// numbers ("1") and lists ("Paid,Shipped").
    /// </summary>
    public string? Status { get; init; }

    public static bool IsKnownStatus(string? name) => name is not null && StatusByName.ContainsKey(name);

    /// <summary>The status of a validated filter.</summary>
    public OrderStatus GetStatus() =>
        Status is not null && StatusByName.TryGetValue(Status, out var status)
            ? status
            : throw new InvalidOperationException("The filter was not validated: its status is missing or unknown.");
}
