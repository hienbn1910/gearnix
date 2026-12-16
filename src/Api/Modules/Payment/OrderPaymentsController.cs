using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Payment.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Payments of the signed-in Customer's orders (Workflow.md §9).</summary>
[ApiController]
[Route("api/orders/{orderId:guid}/payments")]
[Authorize(Policy = Policies.Customer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class OrderPaymentsController(PaymentService paymentService, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>
    /// Starts a new payment for one of the caller's unpaid orders. <c>404</c> when the order does not exist or belongs to
    /// someone else; <c>409 invalid_status</c> when it is not <c>PendingPayment</c> or its payment deadline has passed;
    /// <c>503</c> when this environment has no payment gateway.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<StartPaymentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Start(Guid orderId, CancellationToken cancellationToken)
    {
        var result = await paymentService.StartAsync(currentUser.Id, orderId, cancellationToken);
        // No Location header: there is no endpoint that returns a payment.
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : this.ToProblem(result.Error);
    }
}
