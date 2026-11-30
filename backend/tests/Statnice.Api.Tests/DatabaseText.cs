namespace Statnice.Api.Tests;

/// <summary>Searches the app's database for text, to check that what must not be stored is not.</summary>
public static class DatabaseText
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The tables (of every schema the app owns) with a row whose text contains <paramref name="text"/>.</summary>
    public static async Task<List<string>> RowsContainingAsync(string connectionString, string text)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        var tables = new List<string>();
        await using (var list = new Npgsql.NpgsqlCommand(
            "SELECT format('%I.%I', table_schema, table_name) FROM information_schema.tables " +
            "WHERE table_type = 'BASE TABLE' AND table_schema NOT IN ('pg_catalog', 'information_schema')",
            connection))
        await using (var reader = await list.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var containing = new List<string>();
        foreach (var table in tables)
        {
#pragma warning disable CA2100 // The table names come from the database's own catalogue, quoted by format('%I').
            await using var search = new Npgsql.NpgsqlCommand(
                $"SELECT count(*) FROM {table} AS r WHERE strpos(r::text, @text) > 0", connection);
#pragma warning restore CA2100
            search.Parameters.AddWithValue("text", text);
            if ((long)(await search.ExecuteScalarAsync(Ct))! > 0)
            {
                containing.Add(table);
            }
        }

        return containing;
    }
}
