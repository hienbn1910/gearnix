using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>The stock status rule (Workflow.md §7.1), in one place shared with the staff low-stock filter.</summary>
public static class StockStatuses
{
    /// <param name="available">Units available for a SKU in all active warehouses together; never negative.</param>
    public static StockStatus FromAvailable(int available) => available switch
    {
        <= 0 => StockStatus.OutOfStock,
        <= StockThresholds.LowStockMaxAvailable => StockStatus.LowStock,
        _ => StockStatus.InStock,
    };
}
