using Npgsql;

namespace Gearnix.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Makes the database refuse some changes: a trigger that fails every matching UPDATE, as if the rows were broken, or the
/// first INSERT, as a deadlock would.
/// Only for tests with a database of their own.
/// </summary>
internal static class FailingWrites
{
    /// <param name="condition">SQL written by the tests themselves, never outside input, e.g. <c>OLD.id = '…'</c>.</param>
    /// <param name="sqlState">The error code; by default that of a plain <c>RAISE EXCEPTION</c>.</param>
    public static Task StartAsync(string database, string table, string condition, string sqlState = "P0001") =>
        RunSqlAsync(database, $"""
            CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'refused by the test' USING ERRCODE = '{sqlState}'; END $$;
            CREATE TRIGGER refuse BEFORE UPDATE ON {table} FOR EACH ROW WHEN ({condition}) EXECUTE FUNCTION refuse();
            """);

    /// <summary>
    /// The first INSERT into the table fails with a deadlock, later ones succeed. The count is a sequence, because a
    /// sequence keeps its value when the transaction rolls back.
    /// </summary>
    public static Task DeadlockFirstInsertAsync(string database, string table) =>
        RunSqlAsync(database, $"""
            CREATE SEQUENCE insert_attempts;
            CREATE FUNCTION deadlock_once() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN
                    IF nextval('insert_attempts') = 1 THEN RAISE EXCEPTION 'deadlock by the test' USING ERRCODE = '40P01'; END IF;
                    RETURN NULL;
                END $$;
            CREATE TRIGGER deadlock_once BEFORE INSERT ON {table} FOR EACH STATEMENT EXECUTE FUNCTION deadlock_once();
            """);

    public static Task StopAsync(string database) => RunSqlAsync(database, "DROP FUNCTION refuse() CASCADE");

    private static async Task RunSqlAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
