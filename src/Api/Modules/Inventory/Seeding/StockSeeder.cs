using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Validators;

namespace Gearnix.Api.Modules.Inventory.Seeding;

/// <summary>
/// Seeds initial stock through the goods receipt service, never by inserting stock items (CLAUDE.md invariant 10), so
/// the ledger invariant holds from the first row. Idempotent: only (SKU, warehouse) pairs that have no stock item yet
/// are received, so a second run adds nothing and a run that stopped half-way is completed by the next one.
/// </summary>
public sealed class StockSeeder(
    StockRepository stockRepository,
    WarehouseRepository warehouseRepository,
    GoodsReceiptService goodsReceiptService,
    ILogger<StockSeeder> logger)
{
    /// <param name="plan">SKU ids (passed in by the seed command, ADR 0010), warehouse codes and quantities.</param>
    public async Task SeedAsync(
        IReadOnlyList<(Guid SkuId, string WarehouseCode, int Quantity)> plan, CancellationToken cancellationToken)
    {
        var warehouseIds = await warehouseRepository.GetIdsByCodesAsync(
            plan.Select(line => line.WarehouseCode).Distinct().ToList(), cancellationToken);
        var lines = plan.Select(line => new StockSeedLine(line.SkuId, warehouseIds[line.WarehouseCode], line.Quantity)).ToList();

        // What already exists is read in one query instead of one query per line.
        var existing = await stockRepository.GetExistingStockItemsAsync(
            lines.Select(line => line.SkuId).Distinct().ToList(), warehouseIds.Values.ToList(), cancellationToken);
        var missing = lines.Where(line => !existing.Contains((line.SkuId, line.WarehouseId))).ToList();

        var receipts = ToReceipts(missing);
        foreach (var receipt in receipts)
        {
            var result = await goodsReceiptService.ReceiveAsync(receipt, SeedActor.Id, cancellationToken);
            if (!result.IsSuccess)
            {
                // Seed data is fixed, so an error here is a bug or a broken database: stop loudly.
                throw new InvalidOperationException($"Seeding stock failed: {result.Error.Code}.");
            }
        }

        logger.LogInformation(
            "Stock seed: {LinesReceived} stock items received in {Receipts} receipts, {LinesKept} kept",
            missing.Count, receipts.Count, lines.Count - missing.Count);
    }

    /// <summary>One goods receipt per warehouse, split so that no receipt has more lines than the validator allows.</summary>
    public static IReadOnlyList<GoodsReceiptRequest> ToReceipts(IReadOnlyList<StockSeedLine> lines) =>
        lines.GroupBy(line => line.WarehouseId)
            .SelectMany(warehouse => warehouse
                .Chunk(GoodsReceiptRequestValidator.MaxLines)
                .Select(chunk => new GoodsReceiptRequest(
                    warehouse.Key, chunk.Select(line => new GoodsReceiptLineRequest(line.SkuId, line.Quantity)).ToList())))
            .ToList();
}
