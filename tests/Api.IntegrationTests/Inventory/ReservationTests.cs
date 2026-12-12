using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Inventory.Entities;

using static Gearnix.Api.IntegrationTests.Inventory.InventoryCaller;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// The reservation operations of <c>IInventoryService</c> (issue #63; Workflow.md §7.2, §7.3), called as other modules
/// will call them: inside a transaction the caller owns. Stock is set up through goods receipts (CLAUDE.md invariant 10).
/// </summary>
public sealed class ReservationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task TryReserve_EnoughStock_ReservesEveryLine()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 4));

        var orderId = Guid.CreateVersion7();

        var result = await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3), (skus[1], 4));

        Assert.True(result.IsReserved);
        Assert.Null(result.ShortSkuId);
        Assert.Equal((10, 3), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((4, 4), await ReadStockAsync(factory, skus[1], warehouseId));
        Assert.Equal(
            new Dictionary<Guid, string> { [skus[0]] = "Active", [skus[1]] = "Active" },
            await Ledger.ReadReservationStatusesAsync(orderId));
    }

    [Fact]
    public async Task TryReserve_OneLineShort_ReturnsThatSkuAndTheRollbackUndoesEveryLine()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 2));
        var orderId = Guid.CreateVersion7();

        // skus[0] was created first, so its (version 7) id sorts first: it is reserved before skus[1] fails.
        var result = await ReserveAsync(factory, orderId, warehouseId, (skus[1], 3), (skus[0], 1));

        Assert.False(result.IsReserved);
        Assert.Equal(skus[1], result.ShortSkuId);
        Assert.Equal((10, 0), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((2, 0), await ReadStockAsync(factory, skus[1], warehouseId));
        Assert.Empty(await Ledger.ReadReservationStatusesAsync(orderId));
    }

    [Fact]
    public async Task TryReserve_SeveralLinesShort_ReturnsTheFirstInSkuIdOrder()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 1), (skus[1], 1));

        var result = await ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[1], 2), (skus[0], 2));

        Assert.Equal(skus[0], result.ShortSkuId);
    }

    [Fact]
    public async Task TryReserve_ExactlyTheAvailableUnits_SucceedsAndTheNextUnitIsShort()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));

        var first = await ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 5));
        var second = await ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 1));

        Assert.True(first.IsReserved);
        Assert.Equal(skus[0], second.ShortSkuId);
        Assert.Equal((5, 5), await ReadStockAsync(factory, skus[0], warehouseId));
    }

    [Fact]
    public async Task TryReserve_InactiveWarehouse_IsShort()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin, isActive: false);
        var (_, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (skus[0], 10));

        var result = await ReserveAsync(factory, Guid.CreateVersion7(), warehouse.Id, (skus[0], 1));

        Assert.Equal(skus[0], result.ShortSkuId);
        Assert.Equal((10, 0), await ReadStockAsync(factory, skus[0], warehouse.Id));
    }

    [Fact]
    public async Task TryReserve_SkuWithNoStockItemInTheWarehouse_IsShort()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);

        var result = await ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 1));

        Assert.Equal(skus[0], result.ShortSkuId);
    }

    [Fact]
    public async Task TryReserve_ReservedUnits_CountAsUnavailableInTheStockStatus()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 6));

        await ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 1));
        var status = await WithoutTransactionAsync(factory, inventory => inventory.GetStockStatusAsync([skus[0]], Token));

        // 6 on hand, 1 reserved: 5 available is LowStock, not InStock (GLOSSARY.md: Stock status).
        Assert.Equal(StockStatus.LowStock, status[skus[0]]);
    }

    [Fact]
    public async Task TryReserve_WithoutTransaction_Throws()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 5));

        await Assert.ThrowsAsync<InvalidOperationException>(() => WithoutTransactionAsync(factory,
            inventory => inventory.TryReserveAsync(
                Guid.CreateVersion7(), warehouseId, [new ReservationLine(skus[0], 1)], Token)));

        Assert.Equal((5, 0), await ReadStockAsync(factory, skus[0], warehouseId));
    }

    [Fact]
    public async Task TryReserve_SameSkuTwice_ThrowsArgumentException()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        var skuId = Guid.CreateVersion7();

        await Assert.ThrowsAsync<ArgumentException>(() => InTransactionAsync(factory,
            inventory => inventory.TryReserveAsync(
                Guid.CreateVersion7(), Guid.CreateVersion7(), [new(skuId, 1), new(skuId, 2)], Token),
            _ => true));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task TryReserve_QuantityNotPositive_ThrowsArgumentException(int quantity)
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);

        await Assert.ThrowsAsync<ArgumentException>(() => InTransactionAsync(factory,
            inventory => inventory.TryReserveAsync(
                Guid.CreateVersion7(), Guid.CreateVersion7(), [new(Guid.CreateVersion7(), quantity)], Token),
            _ => true));
    }

    [Fact]
    public async Task Release_ActiveReservations_GivesTheUnitsBackAndReturnsTheCount()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 10));
        var orderId = Guid.CreateVersion7();
        var otherOrderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3), (skus[1], 2));
        await ReserveAsync(factory, otherOrderId, warehouseId, (skus[0], 1));

        var released = await ReleaseAsync(factory, orderId);

        Assert.Equal(2, released);
        // Only this order's units come back; the other order still holds its unit.
        Assert.Equal((10, 1), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((10, 0), await ReadStockAsync(factory, skus[1], warehouseId));
        Assert.Equal(
            new Dictionary<Guid, string> { [skus[0]] = "Released", [skus[1]] = "Released" },
            await Ledger.ReadReservationStatusesAsync(orderId));
        Assert.Equal("Active", (await Ledger.ReadReservationStatusesAsync(otherOrderId))[skus[0]]);
    }

    [Fact]
    public async Task Release_SecondTime_ChangesNothingAndReturnsZero()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3));
        await ReserveAsync(factory, Guid.CreateVersion7(), warehouseId, (skus[0], 2));
        await ReleaseAsync(factory, orderId);

        var released = await ReleaseAsync(factory, orderId);

        Assert.Equal(0, released);
        Assert.Equal((10, 2), await ReadStockAsync(factory, skus[0], warehouseId));
    }

    [Fact]
    public async Task Release_UnknownOrder_ReturnsZero()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);

        Assert.Equal(0, await ReleaseAsync(factory, Guid.CreateVersion7()));
    }

    [Fact]
    public async Task Commit_ActiveReservations_KeepsTheUnitsReservedAndReturnsTheCount()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3), (skus[1], 2));

        var committed = await CommitAsync(factory, orderId);

        Assert.Equal(2, committed);
        Assert.Equal((10, 3), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((10, 2), await ReadStockAsync(factory, skus[1], warehouseId));
        Assert.Equal(
            new Dictionary<Guid, string> { [skus[0]] = "Committed", [skus[1]] = "Committed" },
            await Ledger.ReadReservationStatusesAsync(orderId));
    }

    [Fact]
    public async Task Release_AfterCommit_ChangesNothingAndReturnsZero()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3));
        await CommitAsync(factory, orderId);

        // A paid order keeps its units, even if a late cancellation or expiry asks for them back.
        var released = await ReleaseAsync(factory, orderId);

        Assert.Equal(0, released);
        Assert.Equal((10, 3), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal("Committed", (await Ledger.ReadReservationStatusesAsync(orderId))[skus[0]]);
    }

    [Fact]
    public async Task Commit_AfterRelease_ChangesNothingAndReturnsZero()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3));
        await ReleaseAsync(factory, orderId);

        var committed = await CommitAsync(factory, orderId);

        Assert.Equal(0, committed);
        Assert.Equal((10, 0), await ReadStockAsync(factory, skus[0], warehouseId));
    }

    [Fact]
    public async Task ReleaseAndCommit_WithoutTransaction_Throw()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);

        await Assert.ThrowsAsync<InvalidOperationException>(() => WithoutTransactionAsync(factory,
            inventory => inventory.ReleaseAsync(Guid.CreateVersion7(), Token)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WithoutTransactionAsync(factory,
            inventory => inventory.CommitAsync(Guid.CreateVersion7(), Token)));
    }

    [Fact]
    public async Task Ship_CommittedReservations_TakesTheUnitsOutAndWritesOneShipmentPerLine()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 2);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10), (skus[1], 5));
        var orderId = Guid.CreateVersion7();
        var staffId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3), (skus[1], 2));
        await CommitAsync(factory, orderId);

        var shipped = await ShipAsync(factory, orderId, staffId);

        Assert.Equal(2, shipped);
        Assert.Equal((7, 0), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal((3, 0), await ReadStockAsync(factory, skus[1], warehouseId));
        Assert.Equal(
            new Dictionary<Guid, string> { [skus[0]] = "Shipped", [skus[1]] = "Shipped" },
            await Ledger.ReadReservationStatusesAsync(orderId));
        var shipment = (await ReadLedgerAsync(factory, skus[0], warehouseId))[0]; // newest first
        Assert.Equal(
            (StockMovementType.Shipment, -3, 7, "Order", (Guid?)orderId, (string?)null, staffId),
            (shipment.Type, shipment.QuantityDelta, shipment.OnHandAfter, shipment.ReferenceType, shipment.ReferenceId,
                shipment.Reason, shipment.CreatedBy));
        Assert.Equal(
            [StockMovementType.Shipment, StockMovementType.Receipt],
            (await ReadLedgerAsync(factory, skus[1], warehouseId)).Select(m => m.Type));
        Assert.Empty(await Ledger.FindLedgerMismatchesAsync([warehouseId]));
    }

    [Fact]
    public async Task Ship_BeforeCommit_ChangesNothingAndReturnsZero()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3));

        var shipped = await ShipAsync(factory, orderId, Guid.CreateVersion7());

        Assert.Equal(0, shipped);
        Assert.Equal((10, 3), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal([StockMovementType.Receipt], (await ReadLedgerAsync(factory, skus[0], warehouseId)).Select(m => m.Type));
    }

    [Fact]
    public async Task Ship_SecondTime_ChangesNothingAndReturnsZero()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var (warehouseId, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouseId, (skus[0], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouseId, (skus[0], 3));
        await CommitAsync(factory, orderId);
        await ShipAsync(factory, orderId, Guid.CreateVersion7());

        var shipped = await ShipAsync(factory, orderId, Guid.CreateVersion7());

        Assert.Equal(0, shipped);
        Assert.Equal((7, 0), await ReadStockAsync(factory, skus[0], warehouseId));
        Assert.Equal(
            [StockMovementType.Shipment, StockMovementType.Receipt],
            (await ReadLedgerAsync(factory, skus[0], warehouseId)).Select(m => m.Type));
    }

    [Fact]
    public async Task Ship_FromAWarehouseDeactivatedAfterCommit_StillShips()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);
        using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
        var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
        var (_, skus) = await AdminStockReceiptsTests.NewStockAsync(admin, skuCount: 1);
        await InventoryApi.ReceiveAsync(admin, warehouse.Id, (skus[0], 10));
        var orderId = Guid.CreateVersion7();
        await ReserveAsync(factory, orderId, warehouse.Id, (skus[0], 3));
        await CommitAsync(factory, orderId);
        var deactivate = await admin.PutAsJsonAsync($"/api/admin/warehouses/{warehouse.Id}",
            new { name = warehouse.Name, city = warehouse.City, isActive = false }, Token);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        // An inactive warehouse takes no new reservations, but ships orders already reserved there (GLOSSARY.md).
        var shipped = await ShipAsync(factory, orderId, Guid.CreateVersion7());

        Assert.Equal(1, shipped);
        Assert.Equal((7, 0), await ReadStockAsync(factory, skus[0], warehouse.Id));
    }

    [Fact]
    public async Task Ship_WithoutTransaction_Throws()
    {
        await using var factory = new GearnixApiFactory(postgres.ConnectionString);

        await Assert.ThrowsAsync<InvalidOperationException>(() => WithoutTransactionAsync(factory,
            inventory => inventory.ShipAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), Token)));
    }

    private StockLedger Ledger => new(postgres.ConnectionString);

    private static CancellationToken Token => TestContext.Current.CancellationToken;
}
