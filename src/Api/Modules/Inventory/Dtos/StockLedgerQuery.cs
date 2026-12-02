namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>
/// One page of a stock item's ledger, bound from the query string (?skuId=…&amp;warehouseId=…&amp;cursor=…).
/// The ids are nullable so that a missing one is reported by the validator, not bound as an empty Guid.
/// </summary>
public sealed class StockLedgerQuery
{
    public const int DefaultPageSize = 20;

    public const int MaxPageSize = 100;

    public Guid? SkuId { get; init; }

    public Guid? WarehouseId { get; init; }

    /// <summary>The <c>nextCursor</c> of the previous page; empty for the first page (<see cref="LedgerCursor"/>).</summary>
    public string? Cursor { get; init; }

    public int PageSize { get; init; } = DefaultPageSize;
}
