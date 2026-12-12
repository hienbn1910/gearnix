using Npgsql;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// Reads stock items and ledger sums straight from the database, for invariants only the database can show
/// (Rule.md §9): OnHand of a stock item, SUM(QuantityDelta) == OnHand, whole-database totals. What a movement says
/// (type, reason, creator, OnHandAfter) is read through the ledger endpoint (InventoryApi.GetWholeLedgerAsync).
/// </summary>
internal sealed class StockLedger(string connectionString)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The stock item's OnHand, or <c>null</c> when it has no stock item.</summary>
    public async Task<int?> ReadOnHandAsync(Guid skuId, Guid warehouseId)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT on_hand FROM stock_items WHERE sku_id = @skuId AND warehouse_id = @warehouseId", connection);
        command.Parameters.AddWithValue("skuId", skuId);
        command.Parameters.AddWithValue("warehouseId", warehouseId);
        return await command.ExecuteScalarAsync(Token) as int?;
    }

    /// <summary>
    /// Stock items, among <paramref name="warehouseIds"/>, whose ledger sum differs from OnHand. Empty when the
    /// invariant SUM(QuantityDelta) == OnHand holds for every one of them.
    /// </summary>
    public async Task<IReadOnlyList<string>> FindLedgerMismatchesAsync(IReadOnlyCollection<Guid> warehouseIds)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT s.sku_id::text || '@' || s.warehouse_id::text || ': on_hand ' || s.on_hand
                   || ', ledger ' || COALESCE(SUM(m.quantity_delta), 0)
            FROM stock_items s
            LEFT JOIN stock_movements m ON m.sku_id = s.sku_id AND m.warehouse_id = s.warehouse_id
            WHERE s.warehouse_id = ANY(@warehouseIds)
            GROUP BY s.sku_id, s.warehouse_id, s.on_hand
            HAVING COALESCE(SUM(m.quantity_delta), 0) <> s.on_hand
            """,
            connection);
        command.Parameters.AddWithValue("warehouseIds", warehouseIds.ToArray());
        await using var reader = await command.ExecuteReaderAsync(Token);
        var mismatches = new List<string>();
        while (await reader.ReadAsync(Token))
        {
            mismatches.Add(reader.GetString(0));
        }

        return mismatches;
    }

    /// <summary>Totals over the whole database: stock items, their OnHand, and the ledger by creator and type.</summary>
    public async Task<StockTotals> ReadTotalsAsync(Guid seedActorId)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT (SELECT count(*) FROM stock_items),
                   (SELECT count(DISTINCT sku_id) FROM stock_items),
                   (SELECT COALESCE(sum(on_hand), 0) FROM stock_items),
                   (SELECT count(*) FROM stock_movements),
                   (SELECT count(*) FROM stock_movements WHERE type <> 'Receipt' OR created_by <> @seedActorId)
            """,
            connection);
        command.Parameters.AddWithValue("seedActorId", seedActorId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));
        return new StockTotals(
            reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetInt64(4));
    }

    /// <summary>The SKU's OnHand in every warehouse where it has a stock item, by warehouse id.</summary>
    public async Task<Dictionary<Guid, int>> ReadOnHandByWarehouseAsync(Guid skuId)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT warehouse_id, on_hand FROM stock_items WHERE sku_id = @skuId", connection);
        command.Parameters.AddWithValue("skuId", skuId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        var result = new Dictionary<Guid, int>();
        while (await reader.ReadAsync(Token))
        {
            result[reader.GetGuid(0)] = reader.GetInt32(1);
        }

        return result;
    }

    /// <summary>
    /// Sets a stock item's Reserved directly. Reservations arrive in Week 3; until then this simulates units held for
    /// orders. Allowed only on a fresh database (CLAUDE.md invariant 10, second exception).
    /// </summary>
    public async Task SetReservedAsync(Guid skuId, Guid warehouseId, int reserved)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "UPDATE stock_items SET reserved = @reserved WHERE sku_id = @skuId AND warehouse_id = @warehouseId",
            connection);
        command.Parameters.AddWithValue("reserved", reserved);
        command.Parameters.AddWithValue("skuId", skuId);
        command.Parameters.AddWithValue("warehouseId", warehouseId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
    }

    /// <summary>
    /// The statuses of an order's reservations, by SKU. No service shows reservations, so only the database can
    /// (Rule.md §9).
    /// </summary>
    public async Task<Dictionary<Guid, string>> ReadReservationStatusesAsync(Guid orderId)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT sku_id, status FROM stock_reservations WHERE order_id = @orderId", connection);
        command.Parameters.AddWithValue("orderId", orderId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        var result = new Dictionary<Guid, string>();
        while (await reader.ReadAsync(Token))
        {
            result[reader.GetGuid(0)] = reader.GetString(1);
        }

        return result;
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        return connection;
    }
}

/// <param name="OtherMovements">Movements that are not a Receipt by the seed actor.</param>
internal sealed record StockTotals(long StockItems, long SkusWithStock, long OnHand, long Movements, long OtherMovements);
