using Gearnix.Api.IntegrationTests.Infrastructure;

using Npgsql;

namespace Gearnix.Api.IntegrationTests.Inventory;

/// <summary>
/// The database's protection of the stock ledger (Workflow.md §6.2): movements are meaningful, belong to an existing
/// stock item, and can never be changed or removed. Like <see cref="StockItemConstraintsTests"/>, these tests write rows
/// directly in SQL (the one exception to CLAUDE.md invariant 10), each on a database of its own.
/// </summary>
public sealed class StockMovementConstraintsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Insert_ValidMovement_IsAccepted()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);

        await db.InsertMovementAsync(quantityDelta: 5, onHandAfter: 5);

        Assert.Equal([5], await db.ReadMovementDeltasAsync());
    }

    [Fact]
    public async Task Insert_ZeroQuantity_IsRejectedByTheNonZeroCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);

        var error = await RejectedAsync(() => db.InsertMovementAsync(quantityDelta: 0, onHandAfter: 5));

        Assert.Equal((CheckViolation, "ck_stock_movements_quantity_delta_non_zero"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_NegativeOnHandAfter_IsRejectedByTheOnHandAfterCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);

        var error = await RejectedAsync(() => db.InsertMovementAsync(quantityDelta: -6, onHandAfter: -1));

        Assert.Equal(
            (CheckViolation, "ck_stock_movements_on_hand_after_non_negative"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_UnknownType_IsRejectedByTheTypeCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);

        var error = await RejectedAsync(() => db.InsertMovementAsync(type: "Gift"));

        Assert.Equal((CheckViolation, "ck_stock_movements_type"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_ForAStockItemThatDoesNotExist_IsRejectedByTheStockItemForeignKey()
    {
        // The SKU and the warehouse both exist, but no stock item has been created for the pair.
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await RejectedAsync(() => db.InsertMovementAsync());

        Assert.Equal(
            ("23503", "fk_stock_movements_stock_items_sku_id_warehouse_id"), (error.SqlState, error.ConstraintName));
    }

    [Theory]
    [InlineData("UPDATE stock_movements SET quantity_delta = 50, on_hand_after = 50 WHERE id = @id")]
    [InlineData("DELETE FROM stock_movements WHERE id = @id")]
    [InlineData("TRUNCATE stock_movements")]
    public async Task ChangeOrRemove_ExistingMovement_IsRejectedByTheAppendOnlyTrigger(string sql)
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await db.InsertStockItemAsync(5, 0);
        var id = await db.InsertMovementAsync(quantityDelta: 5, onHandAfter: 5);

        var error = await RejectedAsync(() => db.ExecuteAsync(sql, ("id", id)));

        Assert.Equal("P0001", error.SqlState); // raised by the trigger
        Assert.Contains("append-only", error.MessageText, StringComparison.Ordinal);
        Assert.Equal([5], await db.ReadMovementDeltasAsync());
    }

    private const string CheckViolation = "23514";

    private static async Task<PostgresException> RejectedAsync(Func<Task> write) =>
        await Assert.ThrowsAsync<PostgresException>(write);
}
