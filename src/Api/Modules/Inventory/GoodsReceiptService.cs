using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data.Configurations;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>Goods receipts: adding received units to a warehouse and recording them in the stock ledger (§7.10, §8.4).</summary>
public sealed class GoodsReceiptService(
    StockRepository stock,
    WarehouseRepository warehouses,
    TimeProvider timeProvider,
    ILogger<GoodsReceiptService> logger)
{
    /// <summary>
    /// Records a goods receipt made by <paramref name="actorId"/>. The request is already validated (1–100 lines,
    /// quantities 1–10,000, each SKU at most once). Returns <see cref="InventoryErrors.WarehouseNotFound"/> or
    /// <see cref="InventoryErrors.SkuNotFound"/> when the receipt cannot be recorded; then nothing is recorded.
    /// </summary>
    public async Task<Result<GoodsReceiptResponse>> ReceiveAsync(
        GoodsReceiptRequest request, Guid actorId, CancellationToken cancellationToken)
    {
        // Checked before the transaction opens, to keep the transaction short (Rule.md §3).
        if (!await warehouses.ExistsAsync(request.WarehouseId, cancellationToken))
        {
            return InventoryErrors.WarehouseNotFound;
        }

        var receiptId = Guid.CreateVersion7();

        // Every receipt locks stock items in the same order (by SKU id). Two receipts with the same SKUs in a different
        // order then wait for each other instead of each holding a lock the other needs (a deadlock, §7.2).
        var lines = request.Lines.OrderBy(line => line.SkuId).ToList();
        var received = new List<GoodsReceiptLineResponse>(lines.Count);
        var createdAt = default(DateTimeOffset);

        await using var transaction = await stock.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var line in lines)
            {
                // One atomic statement: creates or adds to the stock item, locks its row until commit, and returns
                // OnHand right after this change. Never read → add in C# → save (CLAUDE.md invariant 1).
                var onHandAfter = await stock.AddToOnHandAsync(
                    line.SkuId, request.WarehouseId, line.Quantity, UtcClock.UtcNow(timeProvider), cancellationToken);

                // The time is taken after the row is locked: a concurrent receipt for this stock item has either
                // committed already (earlier time, smaller OnHandAfter) or waits for us (later time, larger). So the
                // ledger read in time order matches the order of the OnHandAfter values.
                createdAt = UtcClock.UtcNow(timeProvider);
                stock.AddMovement(new StockMovement
                {
                    Id = Guid.CreateVersion7(),
                    SkuId = line.SkuId,
                    WarehouseId = request.WarehouseId,
                    Type = StockMovementType.Receipt,
                    QuantityDelta = line.Quantity,
                    OnHandAfter = onHandAfter,
                    ReferenceType = StockMovement.GoodsReceiptReference,
                    ReferenceId = receiptId,
                    CreatedBy = actorId,
                    CreatedAt = createdAt,
                });
                received.Add(new GoodsReceiptLineResponse(line.SkuId, line.Quantity, onHandAfter));
            }

            // The stock changes and their movements commit together, or not at all (CLAUDE.md invariant 3).
            await stock.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception)
            when (DatabaseFailures.IsForeignKeyViolation(exception, StockItemConfiguration.SkuForeignKey))
        {
            // An unknown SKU: the database refused its stock item (ADR 0010). PostgreSQL has aborted the transaction,
            // so it is rolled back before anything else runs; lines already added are undone with it.
            // Not cancellable: a cancelled request must still undo its work.
            await transaction.RollbackAsync(CancellationToken.None);
            stock.ClearTracked();
            return InventoryErrors.SkuNotFound;
        }

        logger.LogInformation(
            "Goods receipt {ReceiptId} into {WarehouseId}: {LineCount} lines, {Units} units by {UserId}",
            receiptId, request.WarehouseId, received.Count, received.Sum(line => line.Quantity), actorId);

        // The receipt's time is its last movement's time, so the response matches the ledger.
        return new GoodsReceiptResponse(receiptId, request.WarehouseId, createdAt, received);
    }
}
