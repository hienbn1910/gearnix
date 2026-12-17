using Gearnix.Api.Common.Paging;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.UnitTests.Composition;

/// <summary>An Inventory that fails on every call; a test overrides the one it needs.</summary>
internal abstract class UnusedInventory : IInventoryService
{
    public virtual Task<PagedResponse<StockItemView>> GetStockOverviewAsync(
        StockOverviewFilter filter, PageRequest page, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public virtual Task<IReadOnlyDictionary<Guid, string>> GetWarehouseCodesAsync(
        IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<Guid, StockStatus>> GetStockStatusAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<CandidateWarehouse>> GetCandidateWarehousesAsync(
        IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<KeysetResponse<StockMovementView>> GetLedgerAsync(
        Guid skuId, Guid warehouseId, LedgerCursor? after, int pageSize, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<ReservationResult> TryReserveAsync(
        Guid orderId, Guid warehouseId, IReadOnlyCollection<ReservationLine> lines, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<int> ReleaseAsync(Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> CommitAsync(Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> ShipAsync(Guid orderId, Guid actorId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
