using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;

namespace SoapAndSoul.Api.Tests;

/// <summary>A model change needs a migration.</summary>
public class MigrationTests
{
    [Fact]
    public void When_sqlite_migrations_are_compared_with_the_model_Then_they_match() =>
        AssertNoPendingChanges(new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite("Data Source=:memory:"));

    private static void AssertNoPendingChanges(DbContextOptionsBuilder<SoapAndSoulDbContext> options)
    {
        using var db = new SoapAndSoulDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges(), "Run 'dotnet ef migrations add'.");
    }
}
