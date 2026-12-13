using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using Npgsql;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// The database's last line of defense for orders (Workflow.md §6.3): it must refuse impossible orders and order lines
/// even if application code had a bug. Checkout never sends such rows, so these tests write them directly in SQL (the
/// constraint-test exception of CLAUDE.md invariant 10), each on a database of its own.
/// </summary>
public sealed class OrderConstraintsTests(PostgresFixture postgres)
{
    private const string CheckViolation = "23514";
    private const string UniqueViolation = "23505";
    private const string ForeignKeyViolation = "23503";

    [Fact]
    public async Task Insert_ValidOrderWithALine_IsAccepted()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var orderId = await InsertOrderAsync(db);

        await InsertLineAsync(db, orderId);

        Assert.Equal(1, await db.CountAsync("SELECT count(*) FROM order_lines WHERE order_id = @id", ("id", orderId)));
    }

    [Fact]
    public async Task Insert_UnknownStatus_IsRejectedByTheStatusCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertOrderAsync(db, status: "Lost"));

        Assert.Equal((CheckViolation, "ck_orders_status"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_ZeroSubtotal_IsRejectedByTheSubtotalCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertOrderAsync(db, subtotal: 0m, total: 0m));

        Assert.Equal((CheckViolation, "ck_orders_subtotal_positive"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_TotalDifferentFromSubtotal_IsRejectedByTheTotalCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertOrderAsync(db, subtotal: 100m, total: 90m));

        Assert.Equal((CheckViolation, "ck_orders_total_equals_subtotal"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SameOrderNumberTwice_IsRejectedByTheUniqueIndex()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var orderNumber = UniqueOrderNumber();
        await InsertOrderAsync(db, orderNumber: orderNumber);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertOrderAsync(db, orderNumber: orderNumber));

        Assert.Equal((UniqueViolation, "ix_orders_order_number"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SameIdempotencyKeyTwiceForOneCustomer_IsRejectedByTheUniqueIndex()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var customerId = Guid.CreateVersion7();
        var key = Guid.NewGuid().ToString();
        await InsertOrderAsync(db, customerId: customerId, idempotencyKey: key);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertOrderAsync(db, customerId: customerId, idempotencyKey: key));

        Assert.Equal(
            (UniqueViolation, "ix_orders_customer_id_idempotency_key"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SameIdempotencyKeyForTwoCustomers_IsAccepted()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var key = Guid.NewGuid().ToString();
        await InsertOrderAsync(db, idempotencyKey: key);

        await InsertOrderAsync(db, idempotencyKey: key);

        Assert.Equal(2, await db.CountAsync("SELECT count(*) FROM orders WHERE idempotency_key = @key", ("key", key)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task Insert_LineQuantityOutside1To5_IsRejectedByTheQuantityCheck(int quantity)
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var orderId = await InsertOrderAsync(db);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertLineAsync(db, orderId, unitPrice: 10m, quantity: quantity, lineTotal: 10m * quantity));

        Assert.Equal(
            (CheckViolation, "ck_order_lines_quantity_between_1_and_5"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_NegativeUnitPrice_IsRejectedByTheUnitPriceCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var orderId = await InsertOrderAsync(db);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertLineAsync(db, orderId, unitPrice: -1m, quantity: 1, lineTotal: -1m));

        Assert.Equal((CheckViolation, "ck_order_lines_unit_price_not_negative"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_WrongLineTotal_IsRejectedByTheLineTotalCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var orderId = await InsertOrderAsync(db);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertLineAsync(db, orderId, unitPrice: 10m, quantity: 2, lineTotal: 25m));

        Assert.Equal((CheckViolation, "ck_order_lines_line_total"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SameSkuTwiceInOneOrder_IsRejectedByTheUniqueIndex()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var orderId = await InsertOrderAsync(db);
        var skuId = Guid.CreateVersion7();
        await InsertLineAsync(db, orderId, skuId: skuId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertLineAsync(db, orderId, skuId: skuId));

        Assert.Equal((UniqueViolation, "ix_order_lines_order_id_sku_id"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_LineForMissingOrder_IsRejectedByTheForeignKey()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertLineAsync(db, Guid.CreateVersion7()));

        Assert.Equal((ForeignKeyViolation, "fk_order_lines_orders_order_id"), (error.SqlState, error.ConstraintName));
    }

    private static string UniqueOrderNumber() => $"GN-TEST-{Guid.NewGuid():N}";

    private static async Task<Guid> InsertOrderAsync(
        StockDatabase db,
        Guid? customerId = null,
        string? orderNumber = null,
        string? idempotencyKey = null,
        string status = "PendingPayment",
        decimal subtotal = 100m,
        decimal total = 100m)
    {
        var id = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await db.ExecuteAsync(
            """
            INSERT INTO orders (id, order_number, customer_id, status, warehouse_id, subtotal, total, idempotency_key,
                request_hash, shipping_name, shipping_phone, shipping_address, shipping_city, expires_at, created_at,
                updated_at)
            VALUES (@id, @orderNumber, @customerId, @status, @warehouseId, @subtotal, @total, @key, 'hash', 'Name',
                '0900000000', 'Address', 'City', @expiresAt, @now, @now)
            """,
            ("id", id),
            ("orderNumber", orderNumber ?? UniqueOrderNumber()),
            ("customerId", customerId ?? Guid.CreateVersion7()),
            ("status", status),
            ("warehouseId", db.WarehouseId),
            ("subtotal", subtotal),
            ("total", total),
            ("key", idempotencyKey ?? Guid.NewGuid().ToString()),
            ("expiresAt", now.AddMinutes(15)),
            ("now", now));
        return id;
    }

    private static Task InsertLineAsync(
        StockDatabase db,
        Guid orderId,
        Guid? skuId = null,
        decimal unitPrice = 50m,
        int quantity = 2,
        decimal lineTotal = 100m) =>
        db.ExecuteAsync(
            """
            INSERT INTO order_lines (id, order_id, sku_id, product_name_snapshot, variant_name_snapshot,
                sku_code_snapshot, unit_price, quantity, line_total)
            VALUES (@id, @orderId, @skuId, 'Product', 'Variant', 'SKU-1', @unitPrice, @quantity, @lineTotal)
            """,
            ("id", Guid.CreateVersion7()),
            ("orderId", orderId),
            ("skuId", skuId ?? Guid.CreateVersion7()),
            ("unitPrice", unitPrice),
            ("quantity", quantity),
            ("lineTotal", lineTotal));
}
