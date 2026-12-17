using Npgsql;

namespace Gearnix.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Makes the database refuse to change some rows, as if they were broken: a trigger that fails every matching UPDATE.
/// Only for tests with a database of their own.
/// </summary>
internal static class FailingUpdates
{
    /// <param name="condition">SQL written by the tests themselves, never outside input, e.g. <c>OLD.id = '…'</c>.</param>
    /// <param name="sqlState">The error code; by default that of a plain <c>RAISE EXCEPTION</c>.</param>
    public static Task StartAsync(string database, string table, string condition, string sqlState = "P0001") =>
        RunSqlAsync(database, $"""
            CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'refused by the test' USING ERRCODE = '{sqlState}'; END $$;
            CREATE TRIGGER refuse BEFORE UPDATE ON {table} FOR EACH ROW WHEN ({condition}) EXECUTE FUNCTION refuse();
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
