using Gearnix.Api.Common.Errors;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Business errors of the Ordering module (Workflow.md §9).</summary>
public static class OrderingErrors
{
    /// <summary>Also for a SKU that cannot be ordered: a hidden item looks exactly like one that does not exist.</summary>
    public static readonly Error NotFound = new(ErrorCodes.NotFound, ErrorKind.NotFound);

    public static readonly Error CartFull = new("cart_full", ErrorKind.Conflict,
        $"A cart holds at most {CartService.MaxLines} different SKUs. Remove one before adding another.");
}
