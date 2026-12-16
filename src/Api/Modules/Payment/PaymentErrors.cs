using Gearnix.Api.Common.Errors;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Business errors of the Payment module (Workflow.md §9).</summary>
public static class PaymentErrors
{
    /// <summary>Also for another customer's payment: the two are never told apart.</summary>
    public static readonly Error NotFound = new(ErrorCodes.NotFound, ErrorKind.NotFound);

    public static readonly Error AlreadySettled = new("invalid_status", ErrorKind.Conflict,
        "This payment already has an outcome. Start a new payment to try again.");

    public static readonly Error GatewayUnavailable = new(ErrorCodes.ServiceUnavailable, ErrorKind.Unavailable,
        "This environment has no payment gateway.");
}
