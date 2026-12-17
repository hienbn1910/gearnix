using Npgsql;

namespace Gearnix.Api.Common.Errors;

/// <summary>
/// Classifies database exceptions: "temporarily unavailable" (→ 503, Workflow.md §11.3), unique-index and foreign-key
/// violations.
/// </summary>
public static class DatabaseFailures
{
    /// <summary>
    /// True when PostgreSQL cannot be reached or cannot serve right now:
    /// a connection-level Npgsql failure, or a server error of class 08 (connection), 53 (insufficient resources)
    /// or 57P01–57P03 (shutting down / starting up).
    /// Deadlocks (40P01) and serialization failures (40001) are NOT included: the code must retry those
    /// (Workflow.md §11.3), so one that escapes is a bug (500). EF Core may wrap the Npgsql exception,
    /// so the whole inner-exception chain is checked.
    /// </summary>
    public static bool IsUnavailable(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case PostgresException postgres:
                    return IsUnavailableSqlState(postgres.SqlState);
                case NpgsqlException:
                    // Not a server error: the connection itself failed (refused, network, pool timeout).
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when a save failed because it would break the named unique index (SQLSTATE 23505), e.g. two requests
    /// inserting the same SKU code at the same moment. SaveChanges wraps the Npgsql exception in a DbUpdateException, while
    /// ExecuteUpdate and raw SQL throw it as it is, so both are checked.
    /// </summary>
    public static bool IsUniqueViolation(Exception exception, string indexName) =>
        (exception as PostgresException ?? exception.InnerException as PostgresException) is
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        } postgres
        && postgres.ConstraintName == indexName;

    /// <summary>
    /// True when a statement failed because it would break the named foreign key (SQLSTATE 23503), e.g. a goods receipt
    /// for a SKU that does not exist. A raw SQL statement throws the Npgsql exception itself, while SaveChanges wraps it
    /// in a DbUpdateException, so both are checked.
    /// </summary>
    public static bool IsForeignKeyViolation(Exception exception, string constraintName) =>
        (exception as PostgresException ?? exception.InnerException as PostgresException) is
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
        } postgres
        && postgres.ConstraintName == constraintName;

    private static bool IsUnavailableSqlState(string sqlState) =>
        sqlState.StartsWith("08", StringComparison.Ordinal)
        || sqlState.StartsWith("53", StringComparison.Ordinal)
        || sqlState is "57P01" or "57P02" or "57P03";
}
