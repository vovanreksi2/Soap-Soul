using System.Data.Common;

namespace SoapAndSoul.Import;

/// <summary>The old database, read only. Azure SQL in production, tables in memory in the tests.</summary>
internal interface ISourceDatabase
{
    /// <summary>The ids in <c>__EFMigrationsHistory</c>, in order.</summary>
    Task<IReadOnlyList<string>> MigrationsAsync();
    /// <summary>The tables with data: not the ones EF Core keeps for itself (<c>__EF…</c>).</summary>
    Task<IReadOnlyList<string>> TablesAsync();
    Task<long> CountAsync(string table);
    Task<DbDataReader> ReadAsync(string table);
}
