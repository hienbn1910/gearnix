namespace Gearnix.Api.Modules.Inventory.Entities;

/// <summary>
/// The stock of one SKU in one warehouse (Workflow.md §6.2). No stock item means nothing there; once created, a stock
/// item is never removed. There is deliberately no <c>Available</c> property: it is <c>OnHand - Reserved</c>, computed
/// inside queries, so nobody reads it into C#, checks it and saves (Rule.md §4).
/// Quantities only ever change through atomic conditional updates.
/// </summary>
public sealed class StockItem
{
    public Guid Id { get; init; }

    /// <summary>The SKU (Catalog module), referenced by id only.</summary>
    public Guid SkuId { get; init; }

    public Guid WarehouseId { get; init; }

    /// <summary>Units physically in the warehouse.</summary>
    public int OnHand { get; set; }

    /// <summary>Units promised to orders that are not shipped yet.</summary>
    public int Reserved { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }
}
