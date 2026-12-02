using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Inventory.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Stock operations for Warehouse staff and Admins (Workflow.md §9).</summary>
[ApiController]
[Route("api/admin/stock")]
[Authorize(Policy = Policies.Staff)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminStockController(
    GoodsReceiptService goodsReceiptService,
    StockAdjustmentService stockAdjustmentService,
    ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Records a goods receipt. There is no endpoint to fetch one receipt, so the response has no Location.</summary>
    [HttpPost("receipts")]
    [ProducesResponseType<GoodsReceiptResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Receive(GoodsReceiptRequest request, CancellationToken cancellationToken)
    {
        var result = await goodsReceiptService.ReceiveAsync(request, currentUser.Id, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : this.ToProblem(result.Error);
    }

    /// <summary>
    /// Records an adjustment. Admin only: Warehouse staff ship goods, so they must not also correct the numbers
    /// (separation of duties, Workflow.md §3). Policies add up: Staff from the class and Admin here mean Admin.
    /// </summary>
    [HttpPost("adjustments")]
    [Authorize(Policy = Policies.Admin)]
    [ProducesResponseType<StockAdjustmentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Adjust(StockAdjustmentRequest request, CancellationToken cancellationToken)
    {
        var result = await stockAdjustmentService.AdjustAsync(request, currentUser.Id, cancellationToken);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : this.ToProblem(result.Error);
    }
}
