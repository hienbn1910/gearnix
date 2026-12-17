using Gearnix.Api.Common.Paging;
using Gearnix.Api.Data;
using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;

using Microsoft.Extensions.DependencyInjection;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// Calls <see cref="IInventoryService"/> the way another module does (checkout, cancellation, expiry, shipment): in a
/// DI scope of its own, inside a transaction it opens itself, because the service that opens a transaction owns it
/// (Workflow.md §5.3). The reservation operations have no endpoint of their own, so this is their seam (issue #63).
/// </summary>
internal static class InventoryCaller
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Reserves like checkout does: commits when every line was reserved, rolls back otherwise.</summary>
    public static Task<ReservationResult> ReserveAsync(
        GearnixApiFactory factory, Guid orderId, Guid warehouseId, params (Guid SkuId, int Quantity)[] lines) =>
        InTransactionAsync(
            factory,
            inventory => inventory.TryReserveAsync(
                orderId, warehouseId, lines.Select(l => new ReservationLine(l.SkuId, l.Quantity)).ToList(), Token),
            result => result.IsReserved);

    public static Task<int> ReleaseAsync(GearnixApiFactory factory, Guid orderId) =>
        InTransactionAsync(factory, inventory => inventory.ReleaseAsync(orderId, Token), _ => true);

    public static Task<int> CommitAsync(GearnixApiFactory factory, Guid orderId) =>
        InTransactionAsync(factory, inventory => inventory.CommitAsync(orderId, Token), _ => true);

    public static Task<int> ShipAsync(GearnixApiFactory factory, Guid orderId, Guid actorId) =>
        InTransactionAsync(factory, inventory => inventory.ShipAsync(orderId, actorId, Token), _ => true);

    /// <summary>
    /// Opens a scope and a transaction, runs <paramref name="operation"/>, then commits when
    /// <paramref name="commit"/> says so for its result, and rolls back otherwise.
    /// </summary>
    public static async Task<T> InTransactionAsync<T>(
        GearnixApiFactory factory, Func<IInventoryService, Task<T>> operation, Func<T, bool> commit)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Token);
        var result = await operation(scope.ServiceProvider.GetRequiredService<IInventoryService>());
        if (commit(result))
        {
            await transaction.CommitAsync(Token);
        }
        else
        {
            await transaction.RollbackAsync(Token);
        }

        return result;
    }

    /// <summary>Runs <paramref name="operation"/> in a scope of its own, without opening a transaction.</summary>
    public static async Task<T> WithoutTransactionAsync<T>(
        GearnixApiFactory factory, Func<IInventoryService, Task<T>> operation)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<IInventoryService>());
    }

    /// <summary>The stock item's movements, newest first, read through the stock ledger (at most 100).</summary>
    public static async Task<IReadOnlyList<StockMovementView>> ReadLedgerAsync(
        GearnixApiFactory factory, Guid skuId, Guid warehouseId) =>
        (await WithoutTransactionAsync(factory, inventory => inventory.GetLedgerAsync(
            skuId, warehouseId, after: null, pageSize: 100, Token))).Items;

    /// <summary>The stock item's exact quantities, read through the stock overview (null when it has none).</summary>
    public static async Task<(int OnHand, int Reserved)?> ReadStockAsync(
        GearnixApiFactory factory, Guid skuId, Guid warehouseId)
    {
        var page = await WithoutTransactionAsync(factory, inventory => inventory.GetStockOverviewAsync(
            new StockOverviewFilter { SkuId = skuId, WarehouseId = warehouseId }, new PageRequest(), Token));
        return page.Items.SingleOrDefault() is { } item ? (item.OnHand, item.Reserved) : null;
    }
}
