using Gearnix.Api.Common.Paging;
using Gearnix.Api.Composition;
using Gearnix.Api.Modules.Catalog;
using Gearnix.Api.Modules.Catalog.Dtos;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;

namespace Gearnix.Api.UnitTests.Composition;

/// <summary>
/// The composition of the stock overview, at the modules' public interfaces (ADR 0011). Only the case the HTTP tests
/// cannot reach lives here: the foreign key makes a stock item without a Catalog SKU impossible to set up.
/// </summary>
public sealed class StockViewsServiceTests
{
    private static readonly Guid KnownSku = Guid.CreateVersion7();
    private static readonly Guid MissingSku = Guid.CreateVersion7();

    [Fact]
    public async Task GetStockOverview_JoinsTheSkuCodeAndProductName()
    {
        var service = new StockViewsService(new OneItemInventory(KnownSku), new KnownSkuCatalog(), new NoIdentity());

        var page = await service.GetStockOverviewAsync(new StockOverviewFilter(), new PageRequest(), CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal((KnownSku, "NOVAX-128-BLK", "Nova X 5G", 7), (item.SkuId, item.SkuCode, item.ProductName, item.Available));
    }

    [Fact]
    public async Task GetStockOverview_SkuMissingFromCatalog_FailsInsteadOfShowingAnEmptyName()
    {
        var service = new StockViewsService(new OneItemInventory(MissingSku), new KnownSkuCatalog(), new NoIdentity());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetStockOverviewAsync(new StockOverviewFilter(), new PageRequest(), CancellationToken.None));

        Assert.Contains(MissingSku.ToString(), error.Message);
    }

    private sealed class OneItemInventory(Guid skuId) : IInventoryService
    {
        public Task<PagedResponse<StockItemView>> GetStockOverviewAsync(
            StockOverviewFilter filter, PageRequest page, CancellationToken cancellationToken) =>
            Task.FromResult(new PagedResponse<StockItemView>(
                [new StockItemView(skuId, Guid.CreateVersion7(), "HN01", true, 9, 2, 7, DateTimeOffset.UnixEpoch)],
                page.Page, page.PageSize, TotalCount: 1));

        public Task<IReadOnlyDictionary<Guid, StockStatus>> GetStockStatusAsync(
            IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<CandidateWarehouse>> GetCandidateWarehousesAsync(
            IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, string>> GetWarehouseCodesAsync(
            IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<KeysetResponse<StockMovementView>> GetLedgerAsync(
            Guid skuId, Guid warehouseId, LedgerCursor? after, int pageSize, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ReservationResult> TryReserveAsync(
            Guid orderId, Guid warehouseId, IReadOnlyCollection<ReservationLine> lines,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> ReleaseAsync(Guid orderId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> CommitAsync(Guid orderId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> ShipAsync(Guid orderId, Guid actorId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class KnownSkuCatalog : ICatalogService
    {
        public Task<IReadOnlyDictionary<Guid, SkuSummary>> GetSkuSummariesAsync(
            IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, SkuSummary>>(
                new[] { new SkuSummary(KnownSku, "NOVAX-128-BLK", "Nova X 5G") }
                    .Where(s => skuIds.Contains(s.SkuId))
                    .ToDictionary(s => s.SkuId));

        public Task<IReadOnlyDictionary<Guid, CheckoutSku>> GetSkusForCheckoutAsync(
            IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class NoIdentity : IIdentityService
    {
        public Task<IReadOnlyDictionary<Guid, string>> GetUserNamesAsync(
            IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    }
}
