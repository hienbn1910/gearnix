namespace Gearnix.Api.Modules.Ordering.Entities;

/// <summary>
/// One SKU in a cart with its quantity (GLOSSARY.md: Cart line). A SKU appears at most once per cart: the primary key
/// is (CartId, SkuId).
/// </summary>
public sealed class CartItem
{
    public Guid CartId { get; init; }

    /// <summary>The SKU (Catalog module), referenced by id only.</summary>
    public Guid SkuId { get; init; }

    /// <summary>1–5 units (Workflow.md §7.6).</summary>
    public int Quantity { get; init; }
}
