using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>Goods receipts at the same moment (Rule.md §9; issue #42, "The receipt transaction").</summary>
public sealed class StockReceiptConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 20;

    [Fact]
    public async Task Receive_ParallelReceiptsForANewStockItem_CountsEveryUnitAndKeepsTheLedgerInOrder()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        // No stock item exists yet: the first receipts race to create it.
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);

        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel)
            .Select(_ => InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[0], 1))));
        var receipts = await Task.WhenAll(responses.Select(r => r.Content.ReadFromJsonAsync<ReceiptBody>(Token)));
        var ledger = new StockLedger(postgres.ConnectionString);
        var movements = await InventoryApi.GetWholeLedgerAsync(admin, skus[0], warehouseId); // newest first

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(Parallel, await ledger.ReadOnHandAsync(skus[0], warehouseId));
        // Each receipt saw its own exact OnHand after value: 1, 2, …, 20, each exactly once.
        Assert.Equal(Enumerable.Range(1, Parallel), receipts.Select(r => r!.Lines.Single().OnHandAfter).Order());
        // Read in ledger order (time, then id), the running total climbs one by one, like a bank statement.
        Assert.Equal(Enumerable.Range(1, Parallel), movements.Select(m => m.OnHandAfter).Reverse());
        Assert.Empty(await ledger.FindLedgerMismatchesAsync([warehouseId]));
    }

    [Fact]
    public async Task Receive_ParallelReceiptsListingTheSameSkusInOppositeOrder_AllSucceedWithoutDeadlock()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 1), (skus[1], 1)); // both stock items exist

        // Half the receipts list A then B, the other half B then A. Locking in the order the lines were sent would
        // let one receipt hold A and wait for B while another holds B and waits for A: a deadlock (40P01).
        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(i => i % 2 == 0
            ? InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[0], 1), (skus[1], 1))
            : InventoryApi.PostReceiptAsync(admin, warehouseId, (skus[1], 1), (skus[0], 1))));
        var ledger = new StockLedger(postgres.ConnectionString);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.Equal(1 + Parallel, await ledger.ReadOnHandAsync(skus[0], warehouseId));
        Assert.Equal(1 + Parallel, await ledger.ReadOnHandAsync(skus[1], warehouseId));
        Assert.Empty(await ledger.FindLedgerMismatchesAsync([warehouseId]));
    }
}
