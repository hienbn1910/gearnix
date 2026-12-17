using Gearnix.Api.IntegrationTests.Infrastructure;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;
using static Gearnix.Api.IntegrationTests.Inventory.InventoryCaller;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// Reservation operations at the same moment (Rule.md §9; issue #63, "concurrency tests"). Each call runs in its own
/// scope and transaction, as separate requests would.
/// </summary>
public sealed class ReservationConcurrencyTests(PostgresFixture postgres)
{
    private const int Parallel = 20;

    [Fact]
    public async Task TryReserve_ParallelOrdersForTheLastUnit_ExactlyOneSucceeds()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 1));

        var results = await Task.WhenAll(Enumerable.Range(0, Parallel)
            .Select(_ => ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 1))));

        Assert.Equal(1, results.Count(r => r.IsReserved));
        Assert.All(results.Where(r => !r.IsReserved), r => Assert.Equal(skus[0], r.ShortSkuId));
        Assert.Equal((1, 1), await ReadStockAsync(factory, skus[0], warehouseId));
    }

    [Fact]
    public async Task TryReserve_ParallelOrdersListingTheSameSkusInOppositeOrders_AllSucceedWithoutDeadlock()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 100), (skus[1], 100));

        // Half the orders list A then B, the other half B then A. Locking in the order given, two of them could each
        // hold one row the other waits for, and PostgreSQL would abort one with a deadlock (40P01): an exception here.
        var results = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(i => i % 2 == 0
            ? ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 1), (skus[1], 1))
            : ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[1], 1), (skus[0], 1))));

        Assert.All(results, r => Assert.True(r.IsReserved));
        Assert.Equal((100, Parallel), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((100, Parallel), await ReadStockAsync(factory, skus[1], warehouseId));
    }

    [Fact]
    public async Task Release_SameOrderInParallel_GivesTheUnitsBackOnce()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3), (skus[1], 2));
        await ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 4)); // another order's units

        // Cancellation and the expiry job (or a retried job run) release the same order at the same moment.
        var released = await Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ => ReleaseAsync(factory, orderId)));

        Assert.Equal(2, released.Sum());
        Assert.Equal(1, released.Count(count => count > 0));
        Assert.Equal((10, 4), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((10, 0), await ReadStockAsync(factory, skus[1], warehouseId));
    }

    [Fact]
    public async Task CommitAndRelease_SameOrderInParallel_ExactlyOneTakesEffect()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], Parallel));
        var orderIds = Enumerable.Range(0, Parallel).Select(_ => Guid.CreateVersion7()).ToList();
        foreach (var orderId in orderIds)
        {
            Assert.True((await ReserveAsync(factory, orderId, warehouseId, (skus[0], 1))).IsReserved);
        }

        // The payment webhook and the expiry job race on each order.
        var outcomes = await Task.WhenAll(orderIds.Select(async orderId =>
        {
            var both = await Task.WhenAll(CommitAsync(factory, orderId), ReleaseAsync(factory, orderId));
            return (Committed: both[0], Released: both[1]);
        }));

        Assert.All(outcomes, outcome => Assert.Equal(1, outcome.Committed + outcome.Released));
        // Committed orders still hold their unit; released ones gave it back.
        Assert.Equal(
            (Parallel, outcomes.Count(o => o.Committed == 1)), await ReadStockAsync(factory, skus[0], warehouseId));
    }

    [Fact]
    public async Task Ship_SameOrderInParallel_TakesTheUnitsOutOnce()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3), (skus[1], 2));
        await CommitAsync(factory, orderId);

        // Two staff members (or a retried request) ship the same order at the same moment.
        var shipped = await Task.WhenAll(Enumerable.Range(0, Parallel)
            .Select(_ => ShipAsync(factory, orderId, Guid.CreateVersion7())));

        Assert.Equal(2, shipped.Sum());
        Assert.Equal((7, 0), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((8, 0), await ReadStockAsync(factory, skus[1], warehouseId));
        Assert.Equal([-3, 10], (await ReadLedgerAsync(factory, skus[0], warehouseId)).Select(m => m.QuantityDelta));
        Assert.Empty(await new StockLedger(postgres.ConnectionString).FindLedgerMismatchesAsync([warehouseId]));
    }

    /// <summary>
    /// A shipment that had to wait for its stock item is recorded when it got it, not when it started: otherwise the
    /// ledger in time order would put it before the change it waited for, and the OnHandAfter values would not add up.
    /// </summary>
    [Fact]
    public async Task Ship_WaitingForTheStockItem_TakesTheMovementsTimeAfterTheWait()
    {
        var database = await postgres.CreateFreshDatabaseAsync(Token);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var factory = new GearnixApiFactory(
            database, configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3));
        await CommitAsync(factory, orderId);
        await using var other = new NpgsqlConnection(database);
        await other.OpenAsync(Token);
        await using var otherTransaction = await other.BeginTransactionAsync(Token);
        await RunAsync(other, "SELECT 1 FROM stock_items FOR UPDATE");

        var shipping = ShipAsync(factory, orderId, Guid.CreateVersion7());
        await WaitUntilBlockedAsync(database);
        clock.Advance(TimeSpan.FromMinutes(1));
        await otherTransaction.CommitAsync(Token);
        await shipping;

        var ledger = await ReadLedgerAsync(factory, skus[0], warehouseId);
        Assert.Equal(TimeSpan.FromMinutes(1), ledger[0].CreatedAt - ledger[1].CreatedAt); // shipment − receipt
    }

    /// <summary>Waits until a statement in this database waits for a lock.</summary>
    private static async Task WaitUntilBlockedAsync(string database)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(timeout.Token);
        while (await RunAsync(connection,
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'") is 0L)
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    private static async Task<object?> RunAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Token);
    }
}
