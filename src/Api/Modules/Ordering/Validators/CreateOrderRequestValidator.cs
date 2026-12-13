using FluentValidation;

using Gearnix.Api.Modules.Ordering.Dtos;

namespace Gearnix.Api.Modules.Ordering.Validators;

/// <summary>The checkout body (Workflow.md §8.1): 1–20 lines, 1–5 units each, no SKU twice, shipping details.</summary>
public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public const int ShippingNameMaxLength = 100;
    public const int ShippingPhoneMaxLength = 20;
    public const int ShippingAddressMaxLength = 200;
    public const int ShippingCityMaxLength = 100;

    public CreateOrderRequestValidator()
    {
        // As many lines as a cart can hold (Workflow.md §7.6), each SKU once: the database checks the same per order.
        RuleFor(request => request.Items)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(items => items.Count <= CartService.MaxLines)
            .WithMessage($"An order has at most {CartService.MaxLines} lines.")
            .Must(items => !items.Where(item => item is not null).GroupBy(item => item.SkuId).Any(g => g.Count() > 1))
            .WithMessage("A SKU may appear only once.");
        // A null line ({"items":[null]}) is a field error on that line, not a crash.
        RuleForEach(request => request.Items).NotNull().ChildRules(item =>
            item.RuleFor(i => i.Quantity).InclusiveBetween(
                SetCartItemRequestValidator.MinQuantity, SetCartItemRequestValidator.MaxQuantity));

        // NotEmpty also refuses text made only of spaces, and stops the rule before Must sees a null. Lengths count the trimmed text, which is what is stored.
        RuleFor(request => request.ShippingName).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(value => value.Trim().Length <= ShippingNameMaxLength)
            .WithMessage($"At most {ShippingNameMaxLength} characters.");
        RuleFor(request => request.ShippingPhone).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(value => value.Trim().Length <= ShippingPhoneMaxLength)
            .WithMessage($"At most {ShippingPhoneMaxLength} characters.");
        RuleFor(request => request.ShippingAddress).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(value => value.Trim().Length <= ShippingAddressMaxLength)
            .WithMessage($"At most {ShippingAddressMaxLength} characters.");
        RuleFor(request => request.ShippingCity).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(value => value.Trim().Length <= ShippingCityMaxLength)
            .WithMessage($"At most {ShippingCityMaxLength} characters.");
    }
}
