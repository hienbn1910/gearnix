using Gearnix.Api.Common.Auth;
using Gearnix.Api.Common.Errors;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Payment.Dtos;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Payment.MockGateway;

/// <summary>
/// The buttons of the mock payment page (Workflow.md §7.9). Outside Development and Demo this controller does not exist:
/// see <see cref="MockGatewaySetup"/>.
/// </summary>
[ApiController]
[Route("api/mock-gateway/payments/{paymentId:guid}")]
[Authorize(Policy = Policies.Customer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class MockGatewayController(MockPaymentGateway gateway, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>
    /// Settles one of the caller's payments. <c>202</c>: accepted, the webhook is sent in the background. <c>404</c> when the
    /// gateway does not know the payment or it belongs to someone else; <c>409 invalid_status</c> when it already has an
    /// outcome.
    /// </summary>
    [HttpPost("simulate")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public IActionResult Simulate(Guid paymentId, SimulatePaymentRequest request)
    {
        // Validation has already refused a missing outcome.
        var result = gateway.Settle(currentUser.Id, paymentId, request.Outcome!.Value,
            request.Duplicate, TimeSpan.FromSeconds(request.DelaySeconds));
        return result.IsSuccess ? Accepted() : this.ToProblem(result.Error);
    }
}
