using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Adjustments: an Admin's correction of one existing stock item's OnHand, with a reason (§7.10).</summary>
public sealed class StockAdjustmentService(
    StockRepository stock,
    TimeProvider timeProvider,
    ILogger<StockAdjustmentService> logger)
{
    /// <summary>
    /// Records an adjustment made by <paramref name="actorId"/>. The request is already validated. Returns
    /// <see cref="InventoryErrors.StockItemNotFound"/> or <see cref="InventoryErrors.AdjustmentBelowReserved"/> when it
    /// cannot be applied; then nothing is recorded.
    /// </summary>
    public async Task<Result<StockAdjustmentResponse>> AdjustAsync(
        StockAdjustmentRequest request, Guid actorId, CancellationToken cancellationToken)
    {
        var reason = request.Reason.Trim();

        await using var transaction = await stock.BeginTransactionAsync(cancellationToken);

        // The rule "never below Reserved" is the statement's WHERE clause, so it holds even when other requests change
        // the same stock item at the same moment.
        var onHandAfter = await stock.TryAdjustOnHandAsync(
            request.SkuId, request.WarehouseId, request.QuantityDelta, UtcClock.UtcNow(timeProvider), cancellationToken);
        if (onHandAfter is null)
        {
            // Nothing changed. Only now find out why, to choose the error: the answer decides nothing about stock.
            // The UPDATE raised no error, so the transaction is still usable for this read.
            var exists = await stock.StockItemExistsAsync(request.SkuId, request.WarehouseId, cancellationToken);
            await transaction.RollbackAsync(CancellationToken.None);
            return exists ? InventoryErrors.AdjustmentBelowReserved : InventoryErrors.StockItemNotFound;
        }

        // Taken after the update locked the row, so ledger order matches OnHandAfter order (as for goods receipts).
        var movement = new StockMovement
        {
            Id = Guid.CreateVersion7(),
            SkuId = request.SkuId,
            WarehouseId = request.WarehouseId,
            Type = StockMovementType.Adjustment,
            QuantityDelta = request.QuantityDelta,
            OnHandAfter = onHandAfter.Value,
            Reason = reason,
            CreatedBy = actorId,
            CreatedAt = UtcClock.UtcNow(timeProvider),
        };
        stock.AddMovement(movement);
        await stock.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // The reason is free text and may hold personal data, so it is not logged (Rule.md §6); the ledger keeps it.
        logger.LogInformation(
            "Stock adjusted {MovementId}: {SkuId} in {WarehouseId} by {QuantityDelta} to {OnHandAfter} by {UserId}",
            movement.Id, movement.SkuId, movement.WarehouseId, movement.QuantityDelta, movement.OnHandAfter, actorId);

        return new StockAdjustmentResponse(
            movement.Id, movement.SkuId, movement.WarehouseId, movement.QuantityDelta, movement.OnHandAfter, reason,
            movement.CreatedAt);
    }
}
