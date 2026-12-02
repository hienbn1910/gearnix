using Gearnix.Api.Modules.Inventory.Entities;

namespace Gearnix.Api.Modules.Inventory.Dtos;

/// <summary>
/// One stock movement as Inventory knows it. <see cref="CreatedBy"/> is a user id only: the name belongs to Identity
/// and is added outside the module (ADR 0011).
/// </summary>
public sealed record StockMovementView(
    Guid Id,
    StockMovementType Type,
    int QuantityDelta,
    int OnHandAfter,
    string? ReferenceType,
    Guid? ReferenceId,
    string? Reason,
    Guid CreatedBy,
    DateTimeOffset CreatedAt);
