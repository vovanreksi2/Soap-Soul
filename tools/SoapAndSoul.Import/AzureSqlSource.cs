using System.Data.Common;
using System.Diagnostics;
using Azure.Core;
using Azure.Identity;
using Microsoft.Data.SqlClient;

namespace SoapAndSoul.Import;

/// <summary>
/// The Azure SQL database, signed in to as the person logged in to the Azure CLI. The token goes from the CLI straight into
/// the connection, never through a shell. Only the SELECTs below are ever sent.
/// </summary>
internal sealed class AzureSqlSource : ISourceDatabase, IAsyncDisposable
{
    public const string MigrationsSql = "SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId";
    public const string TablesSql = "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE' AND TABLE_SCHEMA = 'dbo' AND LEFT(TABLE_NAME, 4) <> '__EF'";
    public static string CountSql(string table) => $"SELECT COUNT_BIG(*) FROM dbo.[{table}]";
    public static string RowsSql(string table) => $"SELECT * FROM dbo.[{table}]";

    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(10);

    private readonly SqlConnection _connection;

    private AzureSqlSource(SqlConnection connection) => _connection = connection;

    public static string ConnectionString(string server, string database) => new SqlConnectionStringBuilder
    {
        DataSource = $"tcp:{server},1433", InitialCatalog = database, ConnectTimeout = 60, CommandTimeout = 120,
        Encrypt = SqlConnectionEncryptOption.Mandatory, TrustServerCertificate = false,
    }.ToString();

    public static async Task<AzureSqlSource> OpenAsync(string server, string database, TextWriter log)
    {
        // The CLI takes a while to start on Windows.
        var credential = new AzureCliCredential(new AzureCliCredentialOptions { ProcessTimeout = TimeSpan.FromMinutes(1) });
        string token;
        try
        {
            token = (await credential.GetTokenAsync(new TokenRequestContext(["https://database.windows.net/.default"]), default)).Token;
        }
        catch (AuthenticationFailedException e)
        {
            throw new ImportException($"No access token from the Azure CLI (run az login): {e.Message}");
        }

        var waited = Stopwatch.StartNew();
        for (var said = 0; ;)
        {
            var connection = new SqlConnection(ConnectionString(server, database)) { AccessToken = token };
            try
            {
                await connection.OpenAsync();
                return new AzureSqlSource(connection);
            }
            catch (SqlException e)
            {
                await connection.DisposeAsync();
                if (e.Number == AllowanceUsedUp)
                    throw new ImportException($"The free allowance of {database} is used up, so it is paused until the next month. Nothing was read.\n{e.Message}");
                if (WorthWaiting(e.Number) is not { } reason || waited.Elapsed > Patience)
                    throw new ImportException($"Cannot open {database} on {server} (SQL error {e.Number}): {e.Message}");
                if (said != e.Number) log.WriteLine($"{reason} Waiting… ({e.Message})");
                said = e.Number;
                await Task.Delay(Pause);
            }
        }
    }

    private const int AllowanceUsedUp = 42119;

    /// <summary>Why the same sign-in can work a little later; null when it will not.</summary>
    public static string? WorthWaiting(int error) => error switch
    {
        40613 => "The database is resuming.",
        40615 => "The firewall rule is not in effect yet (it can take 5 minutes).",
        18456 => "The server does not accept the new administrator yet.",
        40197 or 40501 or 49918 or -2 => "The server is busy.",
        _ => null,
    };

    public Task<IReadOnlyList<string>> MigrationsAsync() => ColumnAsync(MigrationsSql);

    public Task<IReadOnlyList<string>> TablesAsync() => ColumnAsync(TablesSql);

    public async Task<long> CountAsync(string table)
    {
        await using var command = new SqlCommand(CountSql(table), _connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    public async Task<DbDataReader> ReadAsync(string table) => await new SqlCommand(RowsSql(table), _connection).ExecuteReaderAsync();

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private async Task<IReadOnlyList<string>> ColumnAsync(string sql)
    {
        await using var command = new SqlCommand(sql, _connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync()) values.Add(reader.GetString(0));
        return values;
    }
}
