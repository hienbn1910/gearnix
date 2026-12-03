using Gearnix.Api.IntegrationTests.Infrastructure;

using Npgsql;

using static Gearnix.Api.IntegrationTests.Catalog.CatalogApi;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>A fresh migrated database with one SKU and one warehouse, created through the admin API.</summary>
internal sealed class StockDatabase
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

    /// <summary>Writes a stock item for this database's SKU and warehouse.</summary>
    public Task InsertStockItemAsync(int onHand, int reserved) =>
        InsertStockItemAsync(SkuId, WarehouseId, onHand, reserved);

    public async Task InsertStockItemAsync(Guid skuId, Guid warehouseId, int onHand, int reserved)
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); // no assertion reads it
        await ExecuteAsync(
            """
            INSERT INTO stock_items (id, sku_id, warehouse_id, on_hand, reserved, created_at, updated_at)
            VALUES (@id, @skuId, @warehouseId, @onHand, @reserved, @now, @now)
            """,
            ("id", Guid.CreateVersion7()), ("skuId", skuId), ("warehouseId", warehouseId),
            ("onHand", onHand), ("reserved", reserved), ("now", now));
    }

    /// <summary>Writes a stock movement directly; defaults to a valid Receipt for this database's stock item.</summary>
    public async Task<Guid> InsertMovementAsync(
        int quantityDelta = 5, int onHandAfter = 5, string type = "Receipt", Guid? skuId = null, Guid? warehouseId = null)
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync(
            """
            INSERT INTO stock_movements
                (id, sku_id, warehouse_id, type, quantity_delta, on_hand_after, reference_type, reference_id,
                 created_by, created_at)
            VALUES (@id, @skuId, @warehouseId, @type, @delta, @after, 'GoodsReceipt', @referenceId, @createdBy, @now)
            """,
            ("id", id), ("skuId", skuId ?? SkuId), ("warehouseId", warehouseId ?? WarehouseId), ("type", type),
            ("delta", quantityDelta), ("after", onHandAfter), ("referenceId", Guid.CreateVersion7()),
            ("createdBy", Guid.CreateVersion7()), ("now", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        return id;
    }

    /// <summary>The quantity delta of each movement of this database's stock item, oldest first.</summary>
    public async Task<IReadOnlyList<int>> ReadMovementDeltasAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT quantity_delta FROM stock_movements
            WHERE sku_id = @skuId AND warehouse_id = @warehouseId ORDER BY created_at, id
            """,
            connection);
        command.Parameters.AddWithValue("skuId", SkuId);
        command.Parameters.AddWithValue("warehouseId", WarehouseId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        var deltas = new List<int>();
        while (await reader.ReadAsync(Token))
        {
            deltas.Add(reader.GetInt32(0));
        }

        return deltas;
    }

    public async Task<(int OnHand, int Reserved)> ReadQuantitiesAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT on_hand, reserved FROM stock_items WHERE sku_id = @skuId AND warehouse_id = @warehouseId",
            connection);
        command.Parameters.AddWithValue("skuId", SkuId);
        command.Parameters.AddWithValue("warehouseId", WarehouseId);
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

    /// <summary>Runs a <c>count(*)</c> query and returns the count.</summary>
    public async Task<long> CountAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (long)(await command.ExecuteScalarAsync(Token))!; // count(*) is never null
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(Token);
        return connection;
    }
}
