using FluentValidation;

using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.Modules.Inventory.Validators;

/// <summary>
/// A ledger is always read for one stock item: both ids are required, so one request never walks the whole ledger.
/// </summary>
public sealed class StockLedgerQueryValidator : AbstractValidator<StockLedgerQuery>
{
    public StockLedgerQueryValidator()
    {
        RuleFor(query => query.SkuId).NotNull().NotEqual(Guid.Empty);
        RuleFor(query => query.WarehouseId).NotNull().NotEqual(Guid.Empty);
        RuleFor(query => query.PageSize).InclusiveBetween(1, StockLedgerQuery.MaxPageSize);
        RuleFor(query => query.Cursor)
            .Must(cursor => LedgerCursor.TryDecode(cursor, out _))
            .When(query => !string.IsNullOrEmpty(query.Cursor))
            .WithMessage("The cursor is not valid. Use the nextCursor of the previous page.");
    }
}
