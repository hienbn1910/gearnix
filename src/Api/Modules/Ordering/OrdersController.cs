using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Ordering.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>The signed-in Customer's orders (Workflow.md §9). Orders are always looked up by the caller's id.</summary>
[ApiController]
[Route("api/orders")]
[Authorize(Policy = Policies.Customer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class OrdersController(
    CheckoutService checkoutService, OrderService orderService, ICurrentUser currentUser) : ControllerBase
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>
    /// Checkout: places an order for the confirmed lines (Workflow.md §8.1). <c>201</c> for a new order; <c>200</c> with
    /// the same order when the same request is repeated with the same <c>Idempotency-Key</c>.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<OrderCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<OrderCreatedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Checkout(
        [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        // The key is a client-generated UUID, one per checkout attempt (Workflow.md §7.7). It travels in a header, which
        // FluentValidation does not see, so it is checked here; ValidationProblem goes through the ProblemDetails
        // factory, so the field is reported as "idempotencyKey" with code validation_failed, like every other 400.
        if (!Guid.TryParse(idempotencyKey, out var key))
        {
            ModelState.AddModelError(
                nameof(idempotencyKey), $"The {IdempotencyKeyHeader} header must be a UUID, one per checkout attempt.");
            return ValidationProblem();
        }

        var result = await checkoutService.PlaceOrderAsync(currentUser.Id, key, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return this.ToProblem(result.Error);
        }

        var (order, isNew) = result.Value;
        return isNew ? Created($"/api/orders/{order.Id}", order) : Ok(order);
    }

    /// <summary>The caller's orders, newest first, paginated (default 20, at most 100).</summary>
    // Not named "page": a query key equal to the parameter name would make MVC bind "page.page" instead of "page".
    [HttpGet]
    [ProducesResponseType<PagedResponse<OrderSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] PageRequest paging, CancellationToken cancellationToken) =>
        Ok(await orderService.ListAsync(currentUser.Id, paging, cancellationToken));

    /// <summary>
    /// One of the caller's orders with its lines. <c>404</c> when it does not exist or belongs to someone else: the two
    /// are never told apart. A malformed id does not match the route and is a <c>404</c> as well.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<OrderDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await orderService.GetAsync(currentUser.Id, id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }

    /// <summary>
    /// Cancels one of the caller's unpaid orders and returns it. <c>404</c> when it does not exist or belongs to someone
    /// else; <c>409 invalid_status</c> when it is no longer <c>PendingPayment</c>, also when it is already cancelled.
    /// </summary>
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<OrderDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var result = await orderService.CancelAsync(currentUser.Id, id, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error);
    }
}
