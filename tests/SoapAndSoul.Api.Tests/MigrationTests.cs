using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.SqlServer;

namespace SoapAndSoul.Api.Tests;

/// <summary>Each provider has its own migration set; both must be regenerated when the model changes.</summary>
public class MigrationTests
{
    [Fact]
    public void When_sqlite_migrations_are_compared_with_the_model_Then_they_match() =>
        AssertNoPendingChanges(new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite("Data Source=:memory:"));

    [Fact]
    public void When_sqlserver_migrations_are_compared_with_the_model_Then_they_match() =>
        AssertNoPendingChanges(new DbContextOptionsBuilder<SoapAndSoulDbContext>()
            .UseSqlServer("Server=.;Database=SoapAndSoul", SqlServerDatabase.Configure));

    private static void AssertNoPendingChanges(DbContextOptionsBuilder<SoapAndSoulDbContext> options)
    {
        using var db = new SoapAndSoulDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges(), "Run 'dotnet ef migrations add' for this provider.");
    }
}
