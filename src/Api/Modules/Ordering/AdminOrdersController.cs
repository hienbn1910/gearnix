using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Ordering.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// What Warehouse staff do with orders (Workflow.md §9). Not for Admins: they adjust stock, so they must not also move
/// goods out (separation of duties, §3). Reading orders, which Admins may do, is in Composition (ADR 0011).
/// </summary>
[ApiController]
[Route("api/admin/orders")]
[Authorize(Policy = Policies.WarehouseStaff)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class AdminOrdersController(OrderFulfilmentService fulfilment, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Ships a paid order: its units leave the warehouse (Workflow.md §8.5).</summary>
    [HttpPost("{id:guid}/ship")]
    [ProducesResponseType<OrderStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Ship(Guid id, CancellationToken cancellationToken)
    {
        var result = await fulfilment.ShipAsync(id, currentUser.Id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>Completes a shipped order once it was delivered (simulated).</summary>
    [HttpPost("{id:guid}/complete")]
    [ProducesResponseType<OrderStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Complete(Guid id, CancellationToken cancellationToken)
    {
        var result = await fulfilment.CompleteAsync(id, currentUser.Id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}
