namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>Filters of the stock overview, bound from the query string; all optional, combined with AND.</summary>
public sealed class StockOverviewFilter
{
    public Guid? WarehouseId { get; init; }

    public Guid? SkuId { get; init; }

    /// <summary>
    /// <c>true</c>: only low-stock items, with <see cref="StockThresholds.LowStockMaxAvailable"/> or fewer available.
    /// </summary>
    public bool? LowStock { get; init; }
}
