using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;

namespace SoapAndSoul.Api;

internal static class Database
{
    public static void AddDatabase(this WebApplicationBuilder builder)
    {
        var configured = builder.Configuration.GetConnectionString("Sqlite")
            ?? throw new InvalidOperationException("ConnectionStrings:Sqlite is not configured.");
        var connectionString = SqlitePaths.Resolve(configured, builder.Environment.ContentRootPath);
        builder.Services.AddDbContext<SoapAndSoulDbContext>(o => o.UseSqlite(connectionString));
    }
}
