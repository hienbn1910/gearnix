using FluentValidation;

using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory.Validators;

public sealed class UpdateWarehouseRequestValidator : AbstractValidator<UpdateWarehouseRequest>
{
    public UpdateWarehouseRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(request => WarehouseTextRules.Trim(request.Name))
            .NotEmpty().MaximumLength(WarehouseTextRules.NameMaxLength)
            .OverridePropertyName(nameof(UpdateWarehouseRequest.Name));

        RuleFor(request => WarehouseTextRules.Trim(request.City))
            .NotEmpty().MaximumLength(WarehouseTextRules.CityMaxLength)
            .OverridePropertyName(nameof(UpdateWarehouseRequest.City));
    }
}
