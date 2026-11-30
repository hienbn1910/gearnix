using Gearnix.Api.IntegrationTests.Infrastructure;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// The database's last line of defense for stock items (Workflow.md §6.2): it must refuse impossible rows even if
/// application code had a bug. Application code never relies on these constraints, so the only way to prove them is
/// to write invalid stock items on purpose, directly in SQL (the one exception to CLAUDE.md invariant 10).
/// Each test uses a database of its own, so these rows never reach the shared database, where later tests count stock.
/// </summary>
public sealed class StockItemConstraintsTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData(5, 5)] // fully reserved: Available = 0
    [InlineData(0, 0)]
    [InlineData(10, 3)]
    public async Task Insert_ValidQuantities_IsAccepted(int onHand, int reserved)
    {
        var db = await StockDatabase.CreateAsync(postgres);

        await db.InsertStockItemAsync(db.SkuId, db.WarehouseId, onHand, reserved);

        Assert.Equal((onHand, reserved), await db.ReadQuantitiesAsync(db.SkuId, db.WarehouseId));
    }

    [Fact]
    public async Task Insert_NegativeOnHand_IsRejectedByTheOnHandCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await RejectedAsync(() => db.InsertStockItemAsync(db.SkuId, db.WarehouseId, -1, 0));

        Assert.Equal((CheckViolation, "ck_stock_items_on_hand_non_negative"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_NegativeReserved_IsRejectedByTheReservedCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await RejectedAsync(() => db.InsertStockItemAsync(db.SkuId, db.WarehouseId, 5, -1));

        Assert.Equal((CheckViolation, "ck_stock_items_reserved_non_negative"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_ReservedAboveOnHand_IsRejectedByTheReservedWithinOnHandCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await RejectedAsync(() => db.InsertStockItemAsync(db.SkuId, db.WarehouseId, 3, 4));

        Assert.Equal((CheckViolation, "ck_stock_items_reserved_within_on_hand"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Update_OnHandBelowReserved_IsRejectedAndLeavesTheRowUnchanged()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(db.SkuId, db.WarehouseId, 10, 4);

        // e.g. a buggy negative adjustment that skipped its "cannot go below Reserved" check
        var error = await RejectedAsync(() => db.ExecuteAsync(
            "UPDATE stock_items SET on_hand = on_hand - 7 WHERE sku_id = @skuId AND warehouse_id = @warehouseId",
            ("skuId", db.SkuId), ("warehouseId", db.WarehouseId)));

        Assert.Equal((CheckViolation, "ck_stock_items_reserved_within_on_hand"), (error.SqlState, error.ConstraintName));
        Assert.Equal((10, 4), await db.ReadQuantitiesAsync(db.SkuId, db.WarehouseId));
    }

    [Fact]
    public async Task Insert_SecondStockItemForTheSameSkuAndWarehouse_IsRejectedByTheUniqueIndex()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(db.SkuId, db.WarehouseId, 5, 0);

        var error = await RejectedAsync(() => db.InsertStockItemAsync(db.SkuId, db.WarehouseId, 3, 0));

        Assert.Equal((UniqueViolation, "ix_stock_items_sku_id_warehouse_id"), (error.SqlState, error.ConstraintName));
        Assert.Equal((5, 0), await db.ReadQuantitiesAsync(db.SkuId, db.WarehouseId));
    }

    [Fact]
    public async Task Insert_UnknownSku_IsRejectedByTheSkuForeignKey()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await RejectedAsync(() => db.InsertStockItemAsync(Guid.CreateVersion7(), db.WarehouseId, 5, 0));

        Assert.Equal((ForeignKeyViolation, "fk_stock_items_skus_sku_id"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_UnknownWarehouse_IsRejectedByTheWarehouseForeignKey()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await RejectedAsync(() => db.InsertStockItemAsync(db.SkuId, Guid.CreateVersion7(), 5, 0));

        Assert.Equal(
            (ForeignKeyViolation, "fk_stock_items_warehouses_warehouse_id"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Delete_SkuWithAStockItem_IsRejectedByTheSkuForeignKey()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(db.SkuId, db.WarehouseId, 0, 0);

        // The app never deletes SKUs; this proves an empty stock item still protects its SKU.
        var error = await RejectedAsync(() => db.ExecuteAsync("DELETE FROM skus WHERE id = @id", ("id", db.SkuId)));

        Assert.Equal((ForeignKeyViolation, "fk_stock_items_skus_sku_id"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Delete_WarehouseWithAStockItem_IsRejectedByTheWarehouseForeignKey()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(db.SkuId, db.WarehouseId, 0, 0);

        var error = await RejectedAsync(() =>
            db.ExecuteAsync("DELETE FROM warehouses WHERE id = @id", ("id", db.WarehouseId)));

        Assert.Equal(
            (ForeignKeyViolation, "fk_stock_items_warehouses_warehouse_id"), (error.SqlState, error.ConstraintName));
    }

    private const string CheckViolation = "23514";
    private const string UniqueViolation = "23505";
    private const string ForeignKeyViolation = "23503";

    /// <summary>Runs a write the database must refuse, and returns PostgreSQL's error.</summary>
    private static async Task<PostgresException> RejectedAsync(Func<Task> write) =>
        await Assert.ThrowsAsync<PostgresException>(write);

    /// <summary>A fresh migrated database with one SKU and one warehouse, created through the admin API.</summary>
    private sealed class StockDatabase
    {
        private readonly string _connectionString;

        private StockDatabase(string connectionString, Guid skuId, Guid warehouseId)
        {
            _connectionString = connectionString;
            SkuId = skuId;
            WarehouseId = warehouseId;
        }

        public Guid SkuId { get; }

        public Guid WarehouseId { get; }

        public static async Task<StockDatabase> CreateAsync(PostgresFixture postgres)
        {
            var connectionString = await postgres.CreateFreshDatabaseAsync(Token);
            await using var factory = new GearnixApiFactory(connectionString);
            using var admin = factory.CreateApiClientAs(Guid.CreateVersion7(), "Admin");
            var category = await CreateCategoryAsync(admin);
            var product = await CreateProductAsync(admin, category.Id);
            var sku = await CreateSkuAsync(admin, product.Id, 1_000_000m);
            var warehouse = await InventoryApi.CreateWarehouseAsync(admin);
            return new StockDatabase(connectionString, sku.Id, warehouse.Id);
        }

        public async Task InsertStockItemAsync(Guid skuId, Guid warehouseId, int onHand, int reserved)
        {
            var now = DateTimeOffset.UtcNow;
            await ExecuteAsync(
                """
                INSERT INTO stock_items (id, sku_id, warehouse_id, on_hand, reserved, created_at, updated_at)
                VALUES (@id, @skuId, @warehouseId, @onHand, @reserved, @now, @now)
                """,
                ("id", Guid.CreateVersion7()), ("skuId", skuId), ("warehouseId", warehouseId),
                ("onHand", onHand), ("reserved", reserved), ("now", now));
        }

        public async Task<(int OnHand, int Reserved)> ReadQuantitiesAsync(Guid skuId, Guid warehouseId)
        {
            await using var connection = await OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT on_hand, reserved FROM stock_items WHERE sku_id = @skuId AND warehouse_id = @warehouseId",
                connection);
            command.Parameters.AddWithValue("skuId", skuId);
            command.Parameters.AddWithValue("warehouseId", warehouseId);
            await using var reader = await command.ExecuteReaderAsync(Token);
            Assert.True(await reader.ReadAsync(Token));
            return (reader.GetInt32(0), reader.GetInt32(1));
        }

        public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
        {
            await using var connection = await OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            await command.ExecuteNonQueryAsync(Token);
        }

        private async Task<NpgsqlConnection> OpenAsync()
        {
            var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync(Token);
            return connection;
        }
    }
}
