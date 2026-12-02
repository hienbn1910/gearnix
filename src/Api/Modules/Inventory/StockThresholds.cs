namespace Gearnix.Api.Modules.Inventory;

/// <summary>Stock levels with a business meaning (Workflow.md §7.1, GLOSSARY: Low-stock item, Stock status).</summary>
public static class StockThresholds
{
    /// <summary>
    /// The most units available that still count as low. For staff it applies to one stock item (a low-stock item,
    /// 0 included); for customers, W2-06 applies it to a SKU's total over active warehouses (<c>LowStock</c>: 1–5).
    /// </summary>
    public const int LowStockMaxAvailable = 5;
}
