using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;

namespace SoapAndSoul.Api;

internal static class DatabaseStartup
{
    public const string DotfileVfs = "unix-dotfile";
    public static readonly TimeSpan StaleLockAge = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MigrationTimeout = TimeSpan.FromMinutes(2);

    public static async Task PrepareAsync(SoapAndSoulDbContext db, ILogger logger, TimeSpan? migrationTimeout = null)
    {
        var connectionString = db.Database.GetConnectionString()!;
        RemoveStaleLock(new SqliteConnectionStringBuilder(connectionString), logger);
        await UseDeleteJournalAsync(connectionString);
        await MigrateAsync(db, migrationTimeout ?? MigrationTimeout);
    }

    private static void RemoveStaleLock(SqliteConnectionStringBuilder connection, ILogger logger)
    {
        if (connection.Vfs != DotfileVfs) return;
        var directory = new DirectoryInfo(connection.DataSource + ".lock");
        if (!directory.Exists) return;
        var age = DateTime.UtcNow - directory.LastWriteTimeUtc;
        if (age <= StaleLockAge) return;
        directory.Delete();
        logger.LogWarning("Removed the stale database lock {Lock}, {Minutes} minutes old.", directory.FullName, (int)age.TotalMinutes);
    }

    private static async Task UseDeleteJournalAsync(string connectionString)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=DELETE;";
        var mode = await command.ExecuteScalarAsync() as string;
        if (mode != "delete")
            throw new InvalidOperationException($"The database must use journal_mode=DELETE, but SQLite answered '{mode}'.");
    }

    private static async Task MigrateAsync(SoapAndSoulDbContext db, TimeSpan timeout)
    {
        if (!(await db.Database.GetPendingMigrationsAsync()).Any()) return;
        using var cancellation = new CancellationTokenSource(timeout);
        try
        {
            await db.Database.MigrateAsync(cancellation.Token);
        }
        catch (OperationCanceledException e) when (cancellation.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Migrations did not finish in {timeout.TotalSeconds:0} s. An interrupted migration may have left a row in __EFMigrationsLock: docs/deploy/azure.md, «Recovery».", e);
        }
    }
}
