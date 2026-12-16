using Gearnix.Api.Common.Errors;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Business errors of the Payment module (Workflow.md §9).</summary>
public static class PaymentErrors
{
    public static readonly Error GatewayUnavailable = new(ErrorCodes.ServiceUnavailable, ErrorKind.Unavailable,
        "This environment has no payment gateway.");
}
