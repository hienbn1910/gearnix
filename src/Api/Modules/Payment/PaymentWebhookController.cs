using Gearnix.Api.Common.Errors;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gearnix.Api.Modules.Payment;

/// <summary>
/// Where the payment gateway reports results (Workflow.md §8.2, §9). Anonymous and without the CSRF header, because the
/// caller is a server: its signature is checked instead (ADR 0006).
/// </summary>
[ApiController]
[Route("api/payments/webhook")]
[AllowAnonymous]
public sealed class PaymentWebhookController(
    PaymentWebhookService webhookService, ILogger<PaymentWebhookController> logger) : ControllerBase
{
    private const int MaxBodyBytes = 16 * 1024;

    /// <summary>
    /// Receives a webhook. <c>200</c> when it was applied now or before, so the gateway stops sending it; <c>401</c> without
    /// a valid, recent signature; <c>400</c> when it is not a valid webhook or contradicts what the shop knows; <c>413</c>
    /// when it is too large.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        // No model binding: the signature covers the raw bytes, so they are read before anything interprets them.
        if (await ReadBodyAsync(cancellationToken) is not { } rawBody)
        {
            logger.LogWarning("Payment webhook rejected: larger than {MaxBodyBytes} bytes", MaxBodyBytes);
            return Problem(statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        var result = await webhookService.HandleAsync(
            Request.Headers[WebhookSignature.TimestampHeader].ToString(),
            Request.Headers[WebhookSignature.SignatureHeader].ToString(),
            rawBody,
            cancellationToken);
        return result.IsSuccess ? Ok() : this.ToProblem(result.Error);
    }

    /// <summary>The body, or <c>null</c> when it is larger than a webhook can be: anybody may call this endpoint.</summary>
    private async Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxBodyBytes + 1];
        var length = await Request.Body.ReadAtLeastAsync(
            buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        return length > MaxBodyBytes ? null : buffer[..length];
    }
}
