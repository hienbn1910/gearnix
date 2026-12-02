namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>
/// What customers see for a SKU instead of a quantity (Workflow.md §7.1, GLOSSARY: Stock status). Serialized as a
/// string.
/// </summary>
public enum StockStatus
{
    InStock,
    LowStock,
    OutOfStock,
}
