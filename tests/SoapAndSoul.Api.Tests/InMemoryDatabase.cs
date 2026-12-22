using Microsoft.Data.Sqlite;

namespace SoapAndSoul.Api.Tests;

/// <summary>
/// A throwaway SQLite database for one test host (the class name is historical). It is a temporary file in the
/// journal mode of production (DELETE), not a shared-cache in-memory database: in shared-cache mode a reader that meets a writer's table lock fails at once
/// with SQLITE_LOCKED («database table is locked», a 500) and no busy timeout applies, so a test reading a recipe while
/// the browser auto-saved it failed now and then. In a file readers and writers wait for each other (busy
/// timeout), as in production. It runs the real migrations, query filters and concurrency checks.
/// </summary>
public sealed class InMemoryDatabase : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"soapandsoul-{Guid.NewGuid():N}.db");

    public InMemoryDatabase()
    {
        ConnectionString = new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString();
    }

    public string ConnectionString { get; }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _path, _path + "-journal" })
        {
            try { File.Delete(file); }
            catch (IOException) { } // a temp file left behind is harmless
        }
    }
}
