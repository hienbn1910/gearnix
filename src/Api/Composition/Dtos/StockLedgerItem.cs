using Gearnix.Api.Modules.Inventory.Entities;

namespace Gearnix.Api.Composition.Dtos;

/// <summary>One row of the stock ledger page: a stock movement and the name of the person who made it.</summary>
/// <param name="CreatedByName">The acting user's full name; <c>null</c> when the id is not an account (the seed actor).</param>
public sealed record StockLedgerItem(
    Guid Id,
    StockMovementType Type,
    int QuantityDelta,
    int OnHandAfter,
    string? ReferenceType,
    Guid? ReferenceId,
    string? Reason,
    Guid CreatedBy,
    string? CreatedByName,
    DateTimeOffset CreatedAt);
