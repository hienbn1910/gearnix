using Gearnix.Api.Data;

using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace Gearnix.Api.UnitTests.Data;

/// <summary>
/// Deadlocks (40P01) and serialization failures (40001) re-run the whole transaction, at most 3 more times
/// (Workflow.md §11.3); every other failure is left to the caller at once.
/// </summary>
public sealed class TransactionRetryTests
{
    [Fact]
    public async Task RunAsync_FirstAttemptSucceeds_ReturnsItsResultWithoutRetrying()
    {
        var attempts = 0;

        var result = await TransactionRetry.RunAsync(_ => Task.FromResult(++attempts), CancellationToken.None);

        Assert.Equal((1, 1), (result, attempts));
    }

    [Fact]
    public async Task RunAsync_DeadlockThenSuccess_RetriesAndReturnsTheSuccessfulResult()
    {
        var attempts = 0;

        var result = await TransactionRetry.RunAsync(
            _ => ++attempts == 1 ? throw Postgres("40P01") : Task.FromResult("done"), CancellationToken.None);

        Assert.Equal(("done", 2), (result, attempts));
    }

    [Fact]
    public async Task RunAsync_SerializationFailureWrappedByEfCore_Retries()
    {
        var attempts = 0;

        var result = await TransactionRetry.RunAsync(
            _ => ++attempts == 1
                ? throw new DbUpdateException("Save failed", Postgres("40001"))
                : Task.FromResult("done"),
            CancellationToken.None);

        Assert.Equal(("done", 2), (result, attempts));
    }

    [Fact]
    public async Task RunAsync_DeadlockEveryTime_RunsFourTimesThenRethrows()
    {
        var attempts = 0;

        var error = await Assert.ThrowsAsync<PostgresException>(() => TransactionRetry.RunAsync<int>(
            _ =>
            {
                attempts++;
                throw Postgres("40P01");
            },
            CancellationToken.None));

        Assert.Equal(("40P01", 4), (error.SqlState, attempts));
    }

    [Fact]
    public async Task RunAsync_UniqueViolation_IsNotRetried()
    {
        var attempts = 0;

        await Assert.ThrowsAsync<PostgresException>(() => TransactionRetry.RunAsync<int>(
            _ =>
            {
                attempts++;
                throw Postgres("23505");
            },
            CancellationToken.None));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task RunAsync_NonDatabaseFailure_IsNotRetried()
    {
        var attempts = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => TransactionRetry.RunAsync<int>(
            _ =>
            {
                attempts++;
                throw new InvalidOperationException("bug");
            },
            CancellationToken.None));

        Assert.Equal(1, attempts);
    }

    private static PostgresException Postgres(string sqlState) => new("test failure", "ERROR", "ERROR", sqlState);
}
