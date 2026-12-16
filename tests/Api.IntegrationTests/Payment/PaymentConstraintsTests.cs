using Gearnix.Api.IntegrationTests.Infrastructure;
using Gearnix.Api.IntegrationTests.Inventory;

using Npgsql;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// The database's last line of defense for payments (Workflow.md §6.4): it must refuse impossible payments even if
/// application code had a bug. The API never sends such rows, so these tests write them directly in SQL, each on a
/// database of its own.
/// </summary>
public sealed class PaymentConstraintsTests(PostgresFixture postgres)
{
    private const string CheckViolation = "23514";
    private const string UniqueViolation = "23505";

    [Fact]
    public async Task Insert_SeveralPaymentsWithoutTransactionIdForOneOrder_IsAccepted()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        var orderId = Guid.CreateVersion7();
        await InsertAsync(db, orderId: orderId);

        await InsertAsync(db, orderId: orderId);

        Assert.Equal(2, await db.CountAsync("SELECT count(*) FROM payments WHERE order_id = @id", ("id", orderId)));
    }

    [Fact]
    public async Task Insert_UnknownStatus_IsRejectedByTheStatusCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(db, status: "Lost"));

        Assert.Equal((CheckViolation, "ck_payments_status"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_UnknownProvider_IsRejectedByTheProviderCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(db, provider: "Other"));

        Assert.Equal((CheckViolation, "ck_payments_provider"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_ZeroAmount_IsRejectedByTheAmountCheck()
    {
        var db = await StockDatabase.CreateAsync(postgres);

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(db, amount: 0m));

        Assert.Equal((CheckViolation, "ck_payments_amount_positive"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task Insert_SameProviderTransactionIdTwice_IsRejectedByTheUniqueIndex()
    {
        var db = await StockDatabase.CreateAsync(postgres);
        await InsertAsync(db, providerTransactionId: "mock-1");

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync(db, providerTransactionId: "mock-1"));

        Assert.Equal(
            (UniqueViolation, "ix_payments_provider_transaction_id"), (error.SqlState, error.ConstraintName));
    }

    private static Task InsertAsync(
        StockDatabase db,
        Guid? orderId = null,
        string provider = "Mock",
        string? providerTransactionId = null,
        decimal amount = 100m,
        string status = "Pending") =>
        db.ExecuteAsync(
            """
            INSERT INTO payments (id, order_id, provider, provider_transaction_id, amount, status, created_at, updated_at)
            VALUES (@id, @orderId, @provider, nullif(@transactionId, ''), @amount, @status, @now, @now)
            """,
            ("id", Guid.CreateVersion7()),
            ("orderId", orderId ?? Guid.CreateVersion7()),
            ("provider", provider),
            ("transactionId", providerTransactionId ?? ""),
            ("amount", amount),
            ("status", status),
            ("now", DateTimeOffset.UtcNow));
}
