using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Paging;
using Gearnix.Api.Composition;
using Gearnix.Api.Modules.Identity;
using Gearnix.Api.Modules.Ordering;
using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

namespace Gearnix.Api.UnitTests.Composition;

/// <summary>
/// The composition of the staff's order screens, at the modules' public interfaces (ADR 0011). Only the case the HTTP
/// tests cannot reach lives here: checkout never stores an order in a warehouse that does not exist.
/// </summary>
public sealed class OrderViewsServiceTests
{
    [Fact]
    public async Task GetOrders_WarehouseMissingFromInventory_FailsInsteadOfShowingAnEmptyCode()
    {
        var warehouseId = Guid.CreateVersion7();
        var service = new OrderViewsService(new OneOrder(warehouseId), new NoWarehouses(), new NoIdentity());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetOrdersAsync(new OrderListFilter { Status = "Paid" }, new PageRequest(), CancellationToken.None));

        Assert.Contains(warehouseId.ToString(), error.Message);
    }

    private sealed class OneOrder(Guid warehouseId) : IOrderingService
    {
        public Task<PagedResponse<OrderView>> GetOrdersAsync(
            OrderStatus status, PageRequest page, CancellationToken cancellationToken) =>
            Task.FromResult(new PagedResponse<OrderView>(
                [new OrderView(Guid.CreateVersion7(), "GN-20261217-000001", status, Guid.CreateVersion7(), warehouseId,
                    ItemCount: 1, Total: 100m, DateTimeOffset.UnixEpoch)],
                page.Page, page.PageSize, TotalCount: 1));

        public Task<Result<OrderDetailView>> GetOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<OrderForPayment>> GetOrderForPaymentAsync(
            Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> MarkPaidAsync(Guid orderId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class NoWarehouses : UnusedInventory
    {
        public override Task<IReadOnlyDictionary<Guid, string>> GetWarehouseCodesAsync(
            IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    }

    private sealed class NoIdentity : IIdentityService
    {
        public Task<IReadOnlyDictionary<Guid, string>> GetUserNamesAsync(
            IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    }
}
