using FluentValidation;

using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory.Validators;

public sealed class GoodsReceiptRequestValidator : AbstractValidator<GoodsReceiptRequest>
{
    public const int MaxLines = 100;
    public const int MaxQuantity = 10_000;

    public GoodsReceiptRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(request => request.WarehouseId).NotEmpty();

        // The JSON body may omit "lines" even though the record declares it non-nullable.
        RuleFor(request => request.Lines)
            .NotNull()
            .Must(lines => lines.Count is >= 1 and <= MaxLines)
            .WithMessage($"A goods receipt has 1 to {MaxLines} lines.")
            .Must(lines => lines.Select(line => line?.SkuId).Distinct().Count() == lines.Count)
            .WithMessage("A SKU may appear at most once in a goods receipt.");

        RuleForEach(request => request.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.SkuId).NotEmpty();
            line.RuleFor(l => l.Quantity).InclusiveBetween(1, MaxQuantity);
        });
    }
}
