namespace Gearnix.Api.Modules.Ordering.Entities;

/// <summary>
/// One SKU in an order, with the names and price copied at checkout (GLOSSARY.md: Order line, Snapshot; Workflow.md
/// §6.3, §7.5): later catalog changes never change an existing order.
/// </summary>
public sealed class OrderLine
{
    public Guid Id { get; init; }

    public Guid OrderId { get; init; }

    /// <summary>The SKU (Catalog module), referenced by id only.</summary>
    public Guid SkuId { get; init; }

    public required string ProductNameSnapshot { get; init; }

    public required string VariantNameSnapshot { get; init; }

    public required string SkuCodeSnapshot { get; init; }

    public decimal UnitPrice { get; init; }

    public int Quantity { get; init; }

    /// <summary><see cref="UnitPrice"/> × <see cref="Quantity"/>.</summary>
    public decimal LineTotal { get; init; }
}
