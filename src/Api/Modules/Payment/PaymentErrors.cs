using Gearnix.Api.Common.Errors;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Business errors of the Payment module (Workflow.md §9).</summary>
public static class PaymentErrors
{
    /// <summary>Also for another customer's payment: the two are never told apart.</summary>
    public static readonly Error NotFound = new(ErrorCodes.NotFound, ErrorKind.NotFound);

    public static readonly Error AlreadySettled = new("invalid_status", ErrorKind.Conflict,
        "This payment already has an outcome. Start a new payment to try again.");

    /// <summary>One answer for every reason, so a forger learns nothing from it; the reason is logged.</summary>
    public static readonly Error WebhookNotTrusted = new(ErrorCodes.Unauthorized, ErrorKind.Unauthorized);

    public static readonly Error InvalidWebhook = new(ErrorCodes.ValidationFailed, ErrorKind.Validation,
        "The webhook is not valid.");

    public static readonly Error GatewayUnavailable = new(ErrorCodes.ServiceUnavailable, ErrorKind.Unavailable,
        "This environment has no payment gateway.");
}
