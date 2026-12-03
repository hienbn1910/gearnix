using FluentValidation;

using Gearnix.Api.Modules.Ordering.Dtos;

namespace Gearnix.Api.Modules.Ordering.Validators;

public sealed class SetCartItemRequestValidator : AbstractValidator<SetCartItemRequest>
{
    public const int MinQuantity = 1;
    public const int MaxQuantity = 5;

    public SetCartItemRequestValidator()
    {
        // 1–5 units per cart line (Workflow.md §7.6); the database checks the same range.
        RuleFor(request => request.Quantity).InclusiveBetween(MinQuantity, MaxQuantity);
    }
}
