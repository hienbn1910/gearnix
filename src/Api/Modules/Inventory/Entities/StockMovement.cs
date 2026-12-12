namespace Gearnix.Api.Modules.Inventory.Entities;

/// <summary>
/// One row of the stock ledger: a change to a stock item's <c>OnHand</c> (Workflow.md §6.2). The ledger is
/// append-only: a movement is never changed or removed, and the database refuses both (ADR 0002). Every property is
/// therefore init-only. For every stock item, the sum of its movements' <see cref="QuantityDelta"/> equals its OnHand.
/// </summary>
public sealed class StockMovement
{
    /// <summary>The reference type of movements written by a goods receipt.</summary>
    public const string GoodsReceiptReference = "GoodsReceipt";

    /// <summary>The reference type of movements written by a shipment; the reference id is the order's id.</summary>
    public const string OrderReference = "Order";

    public Guid Id { get; init; }

    public Guid SkuId { get; init; }

    public Guid WarehouseId { get; init; }

    public StockMovementType Type { get; init; }

    /// <summary>The change to OnHand: positive or negative, never 0.</summary>
    public int QuantityDelta { get; init; }

    /// <summary>The stock item's OnHand right after this movement.</summary>
    public int OnHandAfter { get; init; }

    /// <summary>What caused the movement, e.g. <see cref="GoodsReceiptReference"/> or Order.</summary>
    public string? ReferenceType { get; init; }

    /// <summary>
    /// For a goods receipt: its receipt id, shared by all movements of that receipt. For a shipment: the order's id.
    /// </summary>
    public Guid? ReferenceId { get; init; }

    /// <summary>Required for adjustments (W2-04).</summary>
    public string? Reason { get; init; }

    /// <summary>The acting user's id, or the seed actor's for seeded stock. No foreign key: users belong to Identity.</summary>
    public Guid CreatedBy { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}
