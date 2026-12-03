using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using Npgsql;

namespace Gearnix.Api.IntegrationTests.Ordering;

/// <summary>
/// The database's last line of defense for carts (Workflow.md §6.3): it must refuse impossible rows even if application
/// code had a bug. The API never sends such rows, so the only way to prove the constraints is to write carts directly
/// in SQL. Each test uses a database of its own.
/// </summary>
public sealed class CartConstraintsTests(PostgresFixture postgres)
{
    private const string CheckViolation = "23514";
    private const string UniqueViolation = "23505";

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task Insert_QuantityWithin1To5_IsAccepted(int quantity)
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var cartId = await InsertCartAsync(db, Guid.CreateVersion7());

        await InsertItemAsync(db, cartId, quantity);

        Assert.Equal(1, await db.CountAsync("SELECT count(*) FROM cart_items WHERE cart_id = @id", ("id", cartId)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task Insert_QuantityOutside1To5_IsRejectedByTheQuantityCheck(int quantity)
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var cartId = await InsertCartAsync(db, Guid.CreateVersion7());

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertItemAsync(db, cartId, quantity));

        Assert.Equal((CheckViolation, "ck_cart_items_quantity_between_1_and_5"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SecondCartForTheSameCustomer_IsRejectedByTheUniqueIndex()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var customerId = Guid.CreateVersion7();
        await InsertCartAsync(db, customerId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertCartAsync(db, customerId));

        Assert.Equal((UniqueViolation, "ix_carts_customer_id"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SameSkuTwiceInOneCart_IsRejectedByThePrimaryKey()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var cartId = await InsertCartAsync(db, Guid.CreateVersion7());
        await InsertItemAsync(db, cartId, 1);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertItemAsync(db, cartId, 2));

        Assert.Equal((UniqueViolation, "pk_cart_items"), (error.SqlState, error.ConstraintName));
    }

    private static async Task<Guid> InsertCartAsync(StockDatabase db, Guid customerId)
    {
        var id = Guid.CreateVersion7();
        await db.ExecuteAsync(
            "INSERT INTO carts (id, customer_id, updated_at) VALUES (@id, @customerId, @now)",
            ("id", id), ("customerId", customerId), ("now", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        return id;
    }

    private static Task InsertItemAsync(StockDatabase db, Guid cartId, int quantity) =>
        db.ExecuteAsync(
            "INSERT INTO cart_items (cart_id, sku_id, quantity) VALUES (@cartId, @skuId, @quantity)",
            ("cartId", cartId), ("skuId", db.SkuId), ("quantity", quantity));
}
