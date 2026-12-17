using Npgsql;

namespace Gearnix.Api.Data;

/// <summary>
/// Re-runs a whole transaction after a deadlock (40P01) or a serialization failure (40001) (Workflow.md §11.3): such a
/// failure says nothing about the request, so a fresh attempt normally succeeds. EF Core's global
/// <c>EnableRetryOnFailure</c> stays off because it conflicts with manually opened transactions; the places that need a
/// retry (checkout, cancellation, payment webhook, shipment, expiry) call this instead.
/// </summary>
public static class TransactionRetry
{
    /// <summary>Retries after the first attempt, so at most four attempts in all.</summary>
    public const int MaxRetries = 3;

    /// <summary>
    /// Runs <paramref name="attempt"/>, and runs it again after a short random delay (20–100 ms, so two transactions that
    /// collided do not collide again in step) when it fails with a deadlock or a serialization failure. Any other failure,
    /// or the last one, is rethrown. Each attempt must open, and commit or roll back, its own transaction, and must not
    /// rely on anything tracked by an earlier attempt.
    /// </summary>
    public static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> attempt, CancellationToken cancellationToken)
    {
        for (var retry = 0; ; retry++)
        {
            try
            {
                return await attempt(cancellationToken);
            }
            catch (Exception exception) when (retry < MaxRetries && IsTransient(exception))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(20, 101)), cancellationToken);
            }
        }
    }

    /// <summary>EF Core may wrap the Npgsql exception, so the whole inner-exception chain is checked.</summary>
    private static bool IsTransient(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure;
            }
        }

        return false;
    }
}
