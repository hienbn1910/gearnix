using FluentValidation;

using Gearnix.Api.Modules.Catalog.Dtos;

namespace Gearnix.Api.Modules.Catalog.Validators;

/// <summary>
/// The lookup needs at least 2 characters, so one keystroke never lists most of the catalog; trimmed first, the same
/// way the service searches.
/// </summary>
public sealed class SkuLookupQueryValidator : AbstractValidator<SkuLookupQuery>
{
    public const int MinLength = 2;
    public const int MaxLength = 100;

    public SkuLookupQueryValidator()
    {
        RuleFor(query => query.Q == null ? null : query.Q.Trim())
            .NotEmpty()
            .Length(MinLength, MaxLength)
            .OverridePropertyName(nameof(SkuLookupQuery.Q));
    }
}
