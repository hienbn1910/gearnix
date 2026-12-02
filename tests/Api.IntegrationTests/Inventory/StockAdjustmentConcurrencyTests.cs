using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>Adjustments of one stock item at the same moment (Rule.md §9; issue #45).</summary>
public sealed class StockAdjustmentConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 20;

    [Fact]
    public async Task Adjust_ParallelDecreasesBeyondTheStock_ExactlyAsManySucceedAsThereAreUnits()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));

        // 20 Admins each remove 1 unit of a stock item that holds 5.
        var responses = await Task.WhenAll(Enumerable.Range(0, Parallel)
            .Select(_ => InventoryApi.PostAdjustmentAsync(admin, skus[0], warehouseId, -1, "Damaged")));
        var succeeded = responses.Where(r => r.StatusCode == HttpStatusCode.Created).ToList();
        var bodies = await Task.WhenAll(succeeded.Select(r => r.Content.ReadFromJsonAsync<AdjustmentBody>(Token)));
        var problems = await Task.WhenAll(responses.Except(succeeded).Select(ProblemResponse.ReadAsync));
        var ledger = new StockLedger(postgres.ConnectionString);

        Assert.Equal(5, succeeded.Count);
        Assert.All(problems, problem =>
            Assert.Equal((HttpStatusCode.Conflict, "adjustment_below_reserved"), (problem.Status, problem.Code)));
        Assert.Equal(0, await ledger.ReadOnHandAsync(skus[0], warehouseId));
        Assert.Equal([0, 1, 2, 3, 4], bodies.Select(b => b!.OnHandAfter).Order());
        Assert.Empty(await ledger.FindLedgerMismatchesAsync([warehouseId]));
    }
}
