using Gearnix.Api.Common.Errors;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Business errors of the Inventory module (Workflow.md §9).</summary>
public static class InventoryErrors
{
    public static readonly Error NotFound = new(ErrorCodes.NotFound, ErrorKind.NotFound);

    public static readonly Error WarehouseCodeTaken =
        new("warehouse_code_taken", ErrorKind.Conflict, "Another warehouse already uses this warehouse code.");

    public static readonly Error WarehouseNotFound =
        new("warehouse_not_found", ErrorKind.Validation, "The warehouse does not exist.");

    /// <summary>Found by the stock item's foreign key, so it cannot say which line is wrong (ADR 0010).</summary>
    public static readonly Error SkuNotFound =
        new("sku_not_found", ErrorKind.Validation, "A SKU in the goods receipt does not exist.");
}
