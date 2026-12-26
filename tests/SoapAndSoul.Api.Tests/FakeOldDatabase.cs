using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Import;

namespace SoapAndSoul.Api.Tests;

/// <summary>
/// The old Azure SQL database as its driver returns it: rows of Guid, DateTimeOffset, decimal(18,4), bool, int and string.
/// No SQL Server is available to the tests.
/// </summary>
internal sealed class FakeOldDatabase : ISourceDatabase
{
    public required IReadOnlyList<string> Migrations { get; set; }
    public Dictionary<string, DataTable> Tables { get; } = [];

    /// <summary>The rows of a SQLite database; the migrations get other timestamps, as the SQL Server ones had.</summary>
    public static async Task<FakeOldDatabase> FromAsync(SoapAndSoulDbContext db)
    {
        var source = new FakeOldDatabase { Migrations = [.. db.Database.GetMigrations().Select((m, i) => $"20260928{i:000000}_{m[(m.IndexOf('_') + 1)..]}")] };
        await using var connection = db.Database.GetDbConnection();
        await connection.OpenAsync();
        foreach (var type in db.Model.GetEntityTypes())
        {
            var properties = type.GetProperties().ToList();
            var table = new DataTable();
            foreach (var p in properties)
            {
                var clr = p.GetProviderClrType() ?? p.GetTypeMapping().Converter?.ProviderClrType ?? p.ClrType;
                table.Columns.Add(p.GetColumnName(), Nullable.GetUnderlyingType(clr) ?? clr);
            }
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT {string.Join(", ", properties.Select(p => p.GetColumnName()))} FROM {type.GetTableName()}";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                table.Rows.Add([.. table.Columns.Cast<DataColumn>().Select((c, i) => reader.IsDBNull(i) ? DBNull.Value : Value(reader, i, c.DataType))]);
            source.Tables[type.GetTableName()!] = table;
        }
        return source;
    }

    private static object Value(DbDataReader reader, int i, Type type) =>
        type == typeof(Guid) ? reader.GetGuid(i)
        : type == typeof(DateTimeOffset) ? reader.GetFieldValue<DateTimeOffset>(i)
        : type == typeof(decimal) ? decimal.Round(reader.GetDecimal(i), 4) + 0.0000m // SQL Server returns every digit of the scale
        : type == typeof(bool) ? reader.GetBoolean(i)
        : type == typeof(int) ? reader.GetInt32(i)
        : reader.GetString(i);

    public void StopAt(string migration) =>
        Migrations = [.. Migrations.Take(Migrations.ToList().FindIndex(m => m.EndsWith("_" + migration, StringComparison.Ordinal)) + 1)];

    public DataRow Row(string table, Guid id) => Tables[table].Rows.Cast<DataRow>().Single(r => (Guid)r["Id"] == id);

    public Task<IReadOnlyList<string>> MigrationsAsync() => Task.FromResult(Migrations);
    public Task<IReadOnlyList<string>> TablesAsync() => Task.FromResult<IReadOnlyList<string>>([.. Tables.Keys]);
    public Task<long> CountAsync(string table) => Task.FromResult((long)Tables[table].Rows.Count);
    public Task<DbDataReader> ReadAsync(string table) => Task.FromResult<DbDataReader>(Tables[table].CreateDataReader());
}
