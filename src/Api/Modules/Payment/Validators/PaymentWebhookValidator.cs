using FluentValidation;

using Gearnix.Api.Modules.Payment.Dtos;

namespace Gearnix.Api.Modules.Payment.Validators;

/// <summary>Run by <see cref="PaymentWebhookService"/>, because the body is only parsed after its signature was checked.</summary>
public sealed class PaymentWebhookValidator : AbstractValidator<PaymentWebhook>
{
    public const int ProviderTransactionIdMaxLength = 100;

    public PaymentWebhookValidator()
    {
        RuleFor(webhook => webhook.PaymentId).NotEmpty();
        RuleFor(webhook => webhook.ProviderTransactionId).NotEmpty().MaximumLength(ProviderTransactionIdMaxLength)
            .Must(id => !id.Any(char.IsControl)); // PostgreSQL cannot store NUL in text
        RuleFor(webhook => webhook.OrderId).NotEmpty();
        RuleFor(webhook => webhook.Status).IsInEnum();
    }
}
