using FluentValidation;

using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

namespace Gearnix.Api.Modules.Inventory.Validators;

public sealed class CreateWarehouseRequestValidator : AbstractValidator<CreateWarehouseRequest>
{
    public const int CodeMinLength = 2;
    public const int CodeMaxLength = 10;

    public CreateWarehouseRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        // Upper case letters and digits only, e.g. HN01. Checked after normalizing, the same way the service stores it.
        RuleFor(request => request.Code == null ? null : Warehouse.NormalizeCode(request.Code))
            .NotEmpty()
            .Length(CodeMinLength, CodeMaxLength)
            .Matches("^[A-Z0-9]+$")
            .WithMessage("Warehouse code may contain only letters A-Z and digits.")
            .OverridePropertyName(nameof(CreateWarehouseRequest.Code));

        RuleFor(request => WarehouseTextRules.Trim(request.Name))
            .NotEmpty().MaximumLength(WarehouseTextRules.NameMaxLength)
            .OverridePropertyName(nameof(CreateWarehouseRequest.Name));

        RuleFor(request => WarehouseTextRules.Trim(request.City))
            .NotEmpty().MaximumLength(WarehouseTextRules.CityMaxLength)
            .OverridePropertyName(nameof(CreateWarehouseRequest.City));
    }
}
