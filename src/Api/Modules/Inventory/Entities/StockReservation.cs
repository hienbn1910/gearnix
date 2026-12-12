namespace Gearnix.Api.Modules.Inventory.Entities;

/// <summary>
/// Stock held for one line of one order: a quantity of one SKU in one warehouse (Workflow.md §6.2). While it is
/// <see cref="ReservationStatus.Active"/> or <see cref="ReservationStatus.Committed"/>, its quantity is part of the
/// stock item's Reserved. Its status only ever changes through conditional updates (<c>ExecuteUpdateAsync</c> or SQL),
/// so every property is init-only, as on <see cref="StockItem"/>.
/// </summary>
public sealed class StockReservation
{
    public Guid Id { get; init; }

    /// <summary>The order (Ordering module), referenced by id only: Inventory never depends on Ordering (§5.3).</summary>
    public Guid OrderId { get; init; }

    public Guid SkuId { get; init; }

    public Guid WarehouseId { get; init; }

    /// <summary>Units held; always more than 0.</summary>
    public int Quantity { get; init; }

    public ReservationStatus Status { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the status last changed.</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}
