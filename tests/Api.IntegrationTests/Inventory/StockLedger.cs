using Npgsql;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// Reads stock items and the stock ledger straight from the database. Used only for invariants the API cannot show
/// yet: the ledger endpoints arrive in W2-05 (Rule.md §9: "except for invariants only the database can show").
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

    /// <summary>The stock item's movements in ledger order: by time, then id.</summary>
    public async Task<IReadOnlyList<MovementRow>> ReadMovementsAsync(Guid skuId, Guid warehouseId)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT type, quantity_delta, on_hand_after, reference_type, reference_id, created_by
            FROM stock_movements
            WHERE sku_id = @skuId AND warehouse_id = @warehouseId
            ORDER BY created_at, id
            """,
            connection);
        command.Parameters.AddWithValue("skuId", skuId);
        command.Parameters.AddWithValue("warehouseId", warehouseId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        var rows = new List<MovementRow>();
        while (await reader.ReadAsync(Token))
        {
            rows.Add(new MovementRow(
                reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2),
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4),
                reader.GetGuid(5)));
        }

        return rows;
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

    /// <summary>The reason stored on one movement.</summary>
    public async Task<string?> ReadReasonAsync(Guid movementId)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand("SELECT reason FROM stock_movements WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", movementId);
        return await command.ExecuteScalarAsync(Token) as string;
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        return connection;
    }
}

internal sealed record MovementRow(
    string Type, int QuantityDelta, int OnHandAfter, string? ReferenceType, Guid? ReferenceId, Guid CreatedBy);

/// <param name="OtherMovements">Movements that are not a Receipt by the seed actor.</param>
internal sealed record StockTotals(long StockItems, long SkusWithStock, long OnHand, long Movements, long OtherMovements);
