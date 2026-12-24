using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;

namespace SoapAndSoul.Import;

/// <summary>Opens SQLite files. Without pooling, so a closed file can be moved on Windows.</summary>
internal static class SqliteFile
{
    public static async Task<SqliteConnection> OpenAsync(string path, bool foreignKeys = true)
    {
        var connection = new SqliteConnection(ConnectionString(path, foreignKeys));
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>An empty file in production's journal mode: EF Core would create one in WAL mode.</summary>
    public static async Task CreateAsync(string path)
    {
        Delete(path);
        await using var connection = await OpenAsync(path);
        await UseDeleteJournalAsync(connection);
    }

    /// <summary>Answers an error of its own when the file is damaged; <c>unix-dotfile</c> in production cannot open a WAL file.</summary>
    public static async Task UseDeleteJournalAsync(SqliteConnection connection)
    {
        var mode = await connection.ScalarAsync("PRAGMA journal_mode=DELETE") as string;
        if (mode != "delete") throw new ImportException($"The file must use journal_mode=DELETE, but SQLite answered '{mode}'.");
    }

    public static SoapAndSoulDbContext Context(string path) =>
        new(new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite(ConnectionString(path, foreignKeys: true)).Options);

    public static void Delete(string path)
    {
        foreach (var file in new[] { path, path + "-journal" }) File.Delete(file);
    }

    /// <summary>A file somebody else wrote: it must exist, and be whole without a journal next to it.</summary>
    public static void RequireWhole(string path)
    {
        if (!File.Exists(path)) throw new ImportException($"{path} does not exist.");
        foreach (var journal in new[] { path + "-journal", path + "-wal" })
            if (File.Exists(journal)) throw new ImportException($"{journal} belongs to an unfinished write; {path} alone is not whole.");
    }

    /// <summary>What <c>quick_check</c> and <c>foreign_key_check</c> find wrong; empty when nothing.</summary>
    public static async Task<IReadOnlyList<string>> ProblemsAsync(SqliteConnection connection)
    {
        var problems = (await connection.ColumnAsync("PRAGMA quick_check")).Where(line => line != "ok").ToList();
        problems.AddRange((await connection.ColumnAsync("SELECT DISTINCT \"table\" || ' → ' || parent FROM pragma_foreign_key_check"))
            .Select(link => $"broken reference {link}"));
        return problems;
    }

    public static async Task<object?> ScalarAsync(this SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteScalarAsync();
    }

    public static async Task<int> ExecuteAsync(this SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync();
    }

    public static async Task<List<string>> ColumnAsync(this SqliteConnection connection, string sql)
    {
        await using var command = Command(connection, sql, []);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync()) values.Add(reader.GetString(0));
        return values;
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }

    private static string ConnectionString(string path, bool foreignKeys) =>
        new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(path), ForeignKeys = foreignKeys, Pooling = false }.ToString();
}
