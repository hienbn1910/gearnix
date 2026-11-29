using Gearnix.Api.Common.Errors;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Business errors of the Inventory module (Workflow.md §9).</summary>
public static class InventoryErrors
{
    public static readonly Error NotFound = new(ErrorCodes.NotFound, ErrorKind.NotFound);
}
