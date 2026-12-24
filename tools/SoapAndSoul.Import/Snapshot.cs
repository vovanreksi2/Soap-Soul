using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace SoapAndSoul.Import;

/// <summary>
/// Copies the old database into a new SQLite file of today's schema. The file is first migrated only as far as the old
/// database was, the rows are copied as they are, and then the remaining migrations run over them, so their data steps
/// happen exactly as they would have in production.
/// </summary>
internal static class Snapshot
{
    public static async Task CreateAsync(ISourceDatabase source, string path, TextWriter log)
    {
        // Under another name until it is complete: a later run reuses the file.
        var partial = path + ".partial";
        try
        {
            await SqliteFile.CreateAsync(partial);
            await using (var db = SqliteFile.Context(partial))
            {
                var last = LastMigration(await source.MigrationsAsync(), db.Database.GetMigrations().ToList());
                log.WriteLine($"The old database is at {last}.");
                await db.GetService<IMigrator>().MigrateAsync(last);
            }

            await using (var target = await SqliteFile.OpenAsync(partial, foreignKeys: false)) // the tables are copied in any order
                await CopyAsync(source, target, log);

            await using (var db = SqliteFile.Context(partial))
            {
                await db.Database.MigrateAsync();
                await Contents.LoadAsync(db); // every value is readable by the app
            }
            await using (var target = await SqliteFile.OpenAsync(partial))
                if (await SqliteFile.ProblemsAsync(target) is { Count: > 0 } problems)
                    throw new ImportException("The copy of the old database is not consistent: " + string.Join("; ", problems));
            File.Move(partial, path, overwrite: true);
        }
        finally
        {
            SqliteFile.Delete(partial);
        }
    }

    /// <summary>
    /// Our migration that the source stopped at. The SQL Server migrations had the same names with other timestamps, so the
    /// names must be the first ones of ours, in the same order.
    /// </summary>
    private static string LastMigration(IReadOnlyList<string> source, IReadOnlyList<string> ours)
    {
        static string Name(string id) => id[(id.IndexOf('_') + 1)..];
        if (source.Count == 0 || !source.Select(Name).SequenceEqual(ours.Take(source.Count).Select(Name)))
            throw new ImportException($"The migrations of the old database are not the first ones of this checkout: {string.Join(", ", source)}.");
        return ours[source.Count - 1];
    }

    private static async Task CopyAsync(ISourceDatabase source, SqliteConnection target, TextWriter log)
    {
        var tables = await target.ColumnAsync(@"SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\_%' ESCAPE '\' AND name NOT LIKE '\_\_EF%' ESCAPE '\'");
        RequireSame("tables", await source.TablesAsync(), tables);

        await using var transaction = target.BeginTransaction();
        foreach (var table in tables)
        {
            await target.ExecuteAsync($"DELETE FROM \"{table}\""); // the settings row a migration seeds: the old database has its own
            await using (var reader = await source.ReadAsync(table)) await CopyTableAsync(reader, target, table);
            var expected = await source.CountAsync(table);
            var copied = (long)(await target.ScalarAsync($"SELECT COUNT(*) FROM \"{table}\""))!;
            if (copied != expected) throw new ImportException($"{table}: {expected} rows in the old database, {copied} copied.");
            log.WriteLine($"  {table}: {copied} rows");
        }
        await transaction.CommitAsync();
    }

    private static async Task CopyTableAsync(DbDataReader reader, SqliteConnection target, string table)
    {
        var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
        RequireSame($"columns of {table}", columns, await target.ColumnAsync($"SELECT name FROM pragma_table_info('{table}')"));

        await using var insert = target.CreateCommand();
        insert.CommandText = $"INSERT INTO \"{table}\" ({string.Join(", ", columns.Select(c => $"\"{c}\""))}) VALUES ({string.Join(", ", columns.Select((_, i) => $"$p{i}"))})";
        for (var i = 0; i < columns.Count; i++) insert.Parameters.Add(new SqliteParameter($"$p{i}", DBNull.Value));
        while (await reader.ReadAsync())
        {
            // The values go in as they are: the parameter writes a Guid, date, decimal or bool the way EF Core does.
            for (var i = 0; i < columns.Count; i++) insert.Parameters[i].Value = reader.GetValue(i);
            await insert.ExecuteNonQueryAsync();
        }
    }

    private static void RequireSame(string what, IEnumerable<string> source, IEnumerable<string> ours)
    {
        var (theirs, expected) = (source.ToHashSet(), ours.ToHashSet());
        if (!theirs.SetEquals(expected))
            throw new ImportException($"The {what} differ. Only in the old database: [{string.Join(", ", theirs.Except(expected))}]; only here: [{string.Join(", ", expected.Except(theirs))}].");
    }
}
