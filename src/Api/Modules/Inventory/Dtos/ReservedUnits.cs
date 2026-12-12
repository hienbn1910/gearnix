namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>The units one reservation holds, as returned by a status change (<c>RETURNING</c>).</summary>
public sealed class ReservedUnits
{
    public Guid SkuId { get; init; }

    public Guid WarehouseId { get; init; }

    public int Quantity { get; init; }
}
