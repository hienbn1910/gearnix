using FluentValidation;

using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory.Validators;

public sealed class StockAdjustmentRequestValidator : AbstractValidator<StockAdjustmentRequest>
{
    public const int MaxQuantity = 10_000;
    public const int ReasonMinLength = 3;
    public const int ReasonMaxLength = 500;

    public StockAdjustmentRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(request => request.SkuId).NotEmpty();
        RuleFor(request => request.WarehouseId).NotEmpty();

        RuleFor(request => request.QuantityDelta)
            .NotEqual(0)
            .InclusiveBetween(-MaxQuantity, MaxQuantity);

        // Trimmed before validation, the same way the service stores it. The JSON body may omit "reason".
        RuleFor(request => request.Reason == null ? null : request.Reason.Trim())
            .NotEmpty()
            .Length(ReasonMinLength, ReasonMaxLength)
            .OverridePropertyName(nameof(StockAdjustmentRequest.Reason));
    }
}
