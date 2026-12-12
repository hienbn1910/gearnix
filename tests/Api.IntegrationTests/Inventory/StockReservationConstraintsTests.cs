using Gearnix.Api.IntegrationTests.Infrastructure;

using Npgsql;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// The database's protection of reservations (Workflow.md §6.2): a reservation holds a positive quantity of a real stock
/// item, in a known status, and a SKU appears once per order. The service never writes such rows, so these tests write
/// them directly in SQL (the constraint-test exception of CLAUDE.md invariant 10), each on a database of its own.
/// </summary>
public sealed class StockReservationConstraintsTests(PostgresFixture postgres)
{
    private const string CheckViolation = "23514";
    private const string UniqueViolation = "23505";
    private const string ForeignKeyViolation = "23503";

    [Fact]
    public async Task Insert_ValidReservation_IsAccepted()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);
        var orderId = Guid.CreateVersion7();

        await InsertReservationAsync(db, orderId);

        Assert.Equal(
            1, await db.CountAsync("SELECT count(*) FROM stock_reservations WHERE order_id = @id", ("id", orderId)));
    }

    [Fact]
    public async Task Insert_ZeroQuantity_IsRejectedByTheQuantityCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertReservationAsync(db, Guid.CreateVersion7(), quantity: 0));

        Assert.Equal((CheckViolation, "ck_stock_reservations_quantity_positive"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_UnknownStatus_IsRejectedByTheStatusCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertReservationAsync(db, Guid.CreateVersion7(), status: "Lost"));

        Assert.Equal((CheckViolation, "ck_stock_reservations_status"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SameSkuTwiceInOneOrder_IsRejectedByTheUniqueIndex()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);
        var orderId = Guid.CreateVersion7();
        await InsertReservationAsync(db, orderId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertReservationAsync(db, orderId));

        Assert.Equal(
            (UniqueViolation, "ix_stock_reservations_order_id_sku_id"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_ForAStockItemThatDoesNotExist_IsRejectedByTheStockItemForeignKey()
    {
        // The SKU and the warehouse both exist, but no stock item has been created for the pair.
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertReservationAsync(db, Guid.CreateVersion7()));

        Assert.Equal(
            (ForeignKeyViolation, "fk_stock_reservations_stock_items_sku_id_warehouse_id"),
            (error.SqlState, error.ConstraintName));
    }

    private static Task InsertReservationAsync(
        StockDatabase db, Guid orderId, int quantity = 1, string status = "Active")
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); // no assertion reads it
        return db.ExecuteAsync(
            """
            INSERT INTO stock_reservations
                (id, order_id, sku_id, warehouse_id, quantity, status, created_at, updated_at)
            VALUES (@id, @orderId, @skuId, @warehouseId, @quantity, @status, @now, @now)
            """,
            ("id", Guid.CreateVersion7()), ("orderId", orderId), ("skuId", db.SkuId),
            ("warehouseId", db.WarehouseId), ("quantity", quantity), ("status", status), ("now", now));
    }
}
