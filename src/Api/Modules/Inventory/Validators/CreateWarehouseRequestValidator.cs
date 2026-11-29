using FluentValidation;

using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory.Validators;

public sealed class CreateWarehouseRequestValidator : AbstractValidator<CreateWarehouseRequest>
{
    public const int CodeMinLength = 2;
    public const int CodeMaxLength = 10;

    public CreateWarehouseRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        // ASCII letters and digits only, e.g. HN01; the service then stores it upper case. Checked before upper-casing,
        // because some non-ASCII letters upper-case to ASCII ones (Turkish "ı" becomes "I").
        RuleFor(request => WarehouseTextRules.Trim(request.Code))
            .NotEmpty()
            .Length(CodeMinLength, CodeMaxLength)
            .Matches("^[A-Za-z0-9]+$")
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
