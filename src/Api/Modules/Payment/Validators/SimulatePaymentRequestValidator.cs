using FluentValidation;

using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment.Validators;

public sealed class SimulatePaymentRequestValidator : AbstractValidator<SimulatePaymentRequest>
{
    public const int MaxDelaySeconds = 300;

    public SimulatePaymentRequestValidator()
    {
        RuleFor(request => request.Outcome).NotNull().IsInEnum();
        RuleFor(request => request.DelaySeconds).InclusiveBetween(0, MaxDelaySeconds);
    }
}
