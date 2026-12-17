using FluentValidation;

using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.Modules.Ordering.Validators;

public sealed class OrderListFilterValidator : AbstractValidator<OrderListFilter>
{
    public OrderListFilterValidator()
    {
        RuleFor(filter => filter.Status)
            .Must(OrderListFilter.IsKnownStatus)
            .WithMessage($"A status is required, one of: {string.Join(", ", Enum.GetNames<OrderStatus>())}.");
    }
}
