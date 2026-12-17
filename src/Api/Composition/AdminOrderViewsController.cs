using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Composition.Dtos;
using Gearnix.Api.Modules.Ordering.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Composition;

/// <summary>
/// The read-only order screens for Warehouse staff and Admins (Workflow.md §9). They show data from Ordering, Identity and
/// Inventory, so they live outside the modules (ADR 0011). Shipping and completing stay in Ordering's controller.
/// </summary>
[ApiController]
[Route("api/admin/orders")]
[Authorize(Policy = Policies.Staff)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminOrderViewsController(OrderViewsService orderViews) : ControllerBase
{
    /// <summary>
    /// Every customer's orders in one status. Paid and shipped orders, which wait for staff, come oldest first; others
    /// newest first.
    /// </summary>
    // The page parameter is not named "page": MVC would then bind "page.page" instead of "page" (see warehouses).
    [HttpGet]
    [ProducesResponseType<PagedResponse<StaffOrderItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        [FromQuery] PageRequest paging, [FromQuery] OrderListFilter filter, CancellationToken cancellationToken) =>
        Ok(await orderViews.GetOrdersAsync(filter, paging, cancellationToken));

    /// <summary>One order with its lines, shipping details and the time of each status change.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<StaffOrderDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await orderViews.GetOrderAsync(id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}
