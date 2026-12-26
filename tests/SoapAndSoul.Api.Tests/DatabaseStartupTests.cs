using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using SoapAndSoul.Data;

namespace SoapAndSoul.Api.Tests;

public sealed class DatabaseStartupTests : IDisposable
{
    private const string Dotfile = "Vfs=" + DatabaseStartup.DotfileVfs;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "soapandsoul-tests", Guid.NewGuid().ToString("N"));

    private string DatabasePath => Path.Combine(_root, "data", "soap.db");
    private string LockPath => DatabasePath + ".lock";

    [Fact]
    public async Task When_the_folder_and_file_are_missing_Then_they_are_created_and_migrated_in_delete_mode()
    {
        var connectionString = Resolve();

        await PrepareAsync(connectionString);

        Assert.True(File.Exists(DatabasePath));
        Assert.Equal("delete", await ScalarAsync(connectionString, "PRAGMA journal_mode"));
        await using var db = Context(connectionString);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task When_an_existing_file_is_in_wal_mode_Then_it_is_converted_and_keeps_its_data()
    {
        var connectionString = Resolve();
        await PrepareAsync(connectionString);
        Assert.Equal("wal", await ScalarAsync(connectionString, "PRAGMA journal_mode=WAL"));
        await ScalarAsync(connectionString, "UPDATE Settings SET HourlyRate = '150.0'");

        await PrepareAsync(connectionString);

        Assert.Equal("delete", await ScalarAsync(connectionString, "PRAGMA journal_mode"));
        Assert.Equal("150.0", await ScalarAsync(connectionString, "SELECT HourlyRate FROM Settings"));
    }

    [Fact]
    public async Task When_a_migration_lock_was_abandoned_and_nothing_is_pending_Then_startup_succeeds()
    {
        var connectionString = Resolve();
        await PrepareAsync(connectionString);
        await AbandonMigrationLockAsync(connectionString);

        await PrepareAsync(connectionString, TimeSpan.FromSeconds(2)).WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task When_a_migration_lock_was_abandoned_and_migrations_are_pending_Then_startup_fails_until_the_lock_is_dropped()
    {
        var connectionString = Resolve();
        await using (var db = Context(connectionString))
            await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().First());
        await AbandonMigrationLockAsync(connectionString);

        await Assert.ThrowsAsync<TimeoutException>(() =>
            PrepareAsync(connectionString, TimeSpan.FromSeconds(2)).WaitAsync(TimeSpan.FromSeconds(60)));

        await ScalarAsync(connectionString, "DROP TABLE \"__EFMigrationsLock\"");
        await PrepareAsync(connectionString);
        await using var migrated = Context(connectionString);
        Assert.Empty(await migrated.Database.GetPendingMigrationsAsync());
    }

    [UnixFact]
    public async Task When_a_dotfile_lock_is_stale_Then_it_is_removed()
    {
        var connectionString = Resolve(Dotfile);
        Directory.CreateDirectory(LockPath);
        Directory.SetLastWriteTimeUtc(LockPath, DateTime.UtcNow - DatabaseStartup.StaleLockAge - TimeSpan.FromMinutes(1));

        await PrepareAsync(connectionString);

        Assert.False(Directory.Exists(LockPath));
    }

    [UnixFact]
    public async Task When_a_dotfile_lock_is_fresh_Then_it_is_kept_and_startup_fails()
    {
        var connectionString = Resolve(Dotfile + ";Default Timeout=1");
        Directory.CreateDirectory(LockPath);

        var error = await Assert.ThrowsAsync<SqliteException>(() => PrepareAsync(connectionString));

        Assert.Equal(SQLitePCL.raw.SQLITE_BUSY, error.SqliteErrorCode);
        Assert.True(Directory.Exists(LockPath));
    }

    [UnixFact]
    public async Task When_reads_and_writes_meet_over_the_dotfile_lock_Then_they_wait_for_each_other()
    {
        var connectionString = Resolve(Dotfile);
        await PrepareAsync(connectionString);
        const int writers = 4, writes = 15;
        var names = new ConcurrentBag<string>();

        await Task.WhenAll(Enumerable.Range(0, writers).SelectMany(w => new[]
        {
            Task.Run(async () =>
            {
                for (var i = 0; i < writes; i++)
                {
                    await using var db = Context(connectionString);
                    var name = $"{w}-{i}";
                    db.Ingredients.Add(new() { Id = Guid.NewGuid(), Name = name, Version = Guid.NewGuid() });
                    await db.SaveChangesAsync();
                    names.Add(name);
                }
            }),
            Task.Run(async () =>
            {
                for (var i = 0; i < writes; i++)
                {
                    await using var db = Context(connectionString);
                    await db.Ingredients.ToListAsync();
                }
            }),
        }));

        await using var check = Context(connectionString);
        var stored = await check.Ingredients.Select(i => i.Name).ToListAsync();
        Assert.Equal(writers * writes, stored.Count);
        Assert.Equal(names.Order(), stored.Order());
        Assert.False(Directory.Exists(LockPath));
    }

    [Fact]
    public async Task When_one_row_is_saved_while_a_read_is_open_Then_the_save_waits_for_it()
    {
        var connectionString = Resolve();
        await PrepareAsync(connectionString);
        await using var reading = new SqliteConnection(connectionString);
        await reading.OpenAsync();
        var read = reading.BeginTransaction(deferred: true);
        await using (var command = reading.CreateCommand())
        {
            command.Transaction = read;
            command.CommandText = "SELECT COUNT(*) FROM Settings";
            await command.ExecuteScalarAsync();
        }
        await using var db = Context(connectionString);
        var settings = await db.Settings.SingleAsync();
        settings.HourlyRate = 150;

        var save = Task.Run(() => db.SaveChangesAsync());
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(save.IsCompleted);
        await read.DisposeAsync();

        Assert.Equal(1, await save);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Resolve(string options = "") =>
        SqlitePaths.Resolve($"Data Source=data/soap.db;{options}", _root);

    private static SoapAndSoulDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite(connectionString).Options);

    private static async Task PrepareAsync(string connectionString, TimeSpan? migrationTimeout = null)
    {
        await using var db = Context(connectionString);
        await DatabaseStartup.PrepareAsync(db, NullLogger.Instance, migrationTimeout);
    }

    private static Task AbandonMigrationLockAsync(string connectionString) => ScalarAsync(connectionString,
        """
        CREATE TABLE IF NOT EXISTS "__EFMigrationsLock" ("Id" INTEGER NOT NULL CONSTRAINT "PK___EFMigrationsLock" PRIMARY KEY, "Timestamp" TEXT NOT NULL);
        INSERT INTO "__EFMigrationsLock" ("Id", "Timestamp") VALUES (1, '2026-12-22 00:00:00+00:00');
        """);

    private static async Task<string?> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (await command.ExecuteScalarAsync())?.ToString();
    }
}

public sealed class UnixFactAttribute : FactAttribute
{
    public UnixFactAttribute(string reason = "The unix-dotfile VFS exists only on Unix.")
    {
        if (OperatingSystem.IsWindows()) Skip = reason;
    }
}
