using System.Data;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Import;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

/// <summary>#111: the copy of the old Azure SQL database in SQLite.</summary>
public class ImportSnapshotTests(ImportFixture fixture) : IClassFixture<ImportFixture>
{
    private readonly string _path = Path.Combine(fixture.Folder, Guid.NewGuid().ToString("N") + ".db");

    /// <summary>An old database with a value in every column, as the driver of SQL Server returns it.</summary>
    private async Task<(ImportCase Case, FakeOldDatabase Source)> SourceAsync(params Recipe[] recipes)
    {
        var files = new ImportCase(fixture);
        await ImportCase.WriteAsync(files.Old, async db =>
        {
            db.Recipes.AddRange(recipes);
            var settings = await db.Settings.SingleAsync();
            (settings.HourlyRate, settings.Version) = (150.25m, Guid.NewGuid());
        });
        return (files, await ImportCase.ReadAsync(files.Old, FakeOldDatabase.FromAsync));
    }

    private static Recipe NewRecipe(CosmeticLine line, decimal? weight, params (Guid Ingredient, decimal Amount)[] items)
    {
        var id = Guid.CreateVersion7();
        // Seven decimals of a second and an offset, as datetimeoffset(7) keeps them.
        var at = new DateTimeOffset(2026, 11, 5, 18, 30, 15, TimeSpan.FromHours(2)).AddTicks(1234567);
        return new Recipe
        {
            Id = id, Line = line, Name = Unique("Лавандове «мило»"), Description = "Опис\nдругий рядок", Weight = weight, TimeMinutes = 40, BatchSize = 6,
            PhotoUrl = "/images/a.webp", IsDraft = true, CreatedAt = at, UpdatedAt = at.AddDays(1), Version = Guid.NewGuid(),
            Items = [.. items.Select((x, i) => new RecipeItem { RecipeId = id, IngredientId = x.Ingredient, Amount = x.Amount, Position = i })],
            Batches = [new RecipeBatch { Id = Guid.CreateVersion7(), RecipeId = id, Pieces = 12, Minutes = 45, PreviousMinutes = 40, PieceWeight = weight, CreatedAt = at, UpdatedAt = at, Version = Guid.NewGuid() }],
        };
    }

    [Fact]
    public async Task When_the_old_rows_are_copied_Then_they_are_stored_exactly_as_the_app_stores_them()
    {
        var molds = Entries(CategoryKey.Mold);
        var (files, source) = await SourceAsync(NewRecipe(CosmeticLine.Soap, 71.5m, (molds[0], 1), (molds[1], 0.0125m)));

        await Snapshot.CreateAsync(source, _path, TextWriter.Null);

        Assert.Equal(await ImportCase.DumpAsync(files.Old), await ImportCase.DumpAsync(_path));
        Assert.Equal("delete", await ScalarAsync("PRAGMA journal_mode"));
    }

    [Fact]
    public async Task When_the_old_database_stopped_at_an_earlier_migration_Then_the_later_ones_run_over_its_rows()
    {
        var (extract, wax) = (Entries(CategoryKey.Extract)[0], Entries(CategoryKey.SoapBase)[0]);
        var soap = NewRecipe(CosmeticLine.Soap, 71, (extract, 0.15m));
        var candle = NewRecipe(CosmeticLine.Candle, 170, (wax, 170));
        var (_, source) = await SourceAsync(soap, candle);
        source.StopAt("IngredientToOrder"); // the columns were the same; what follows changed the rows
        source.Row("Ingredients", extract)["Unit"] = "Drop";
        source.Row("Ingredients", extract)["TypicalAmount"] = 3.0000m;
        source.Tables["RecipeItems"].Rows.Cast<DataRow>().Single(r => (Guid)r["RecipeId"] == soap.Id)["Amount"] = 7.0000m;

        await Snapshot.CreateAsync(source, _path, TextWriter.Null);

        var converted = await ImportCase.IngredientAsync(_path, extract);
        Assert.Equal((MeasureUnit.Milliliter, 0.15m), (converted.Unit, converted.TypicalAmount));
        Assert.Equal(0.35m, Assert.Single((await ImportCase.RecipeAsync(_path, soap.Id)).Items).Amount);
        var poured = await ImportCase.RecipeAsync(_path, candle.Id);
        Assert.Null(poured.Weight);
        Assert.Equal(170, Assert.Single(poured.Items).Amount); // the table was rebuilt and its items survived
        Assert.Equal(150.25m, await ImportCase.ReadAsync(_path, db => db.Settings.Select(s => s.HourlyRate).SingleAsync())); // one row, the old one
        Assert.Empty(await ImportCase.ReadAsync(_path, db => db.Database.GetPendingMigrationsAsync()));
    }

    [Fact]
    public async Task When_the_old_database_has_a_column_this_checkout_does_not_know_Then_nothing_is_written()
    {
        var (_, source) = await SourceAsync();
        source.Tables["Recipes"].Columns.Add("Rating", typeof(int));

        var error = await Assert.ThrowsAsync<ImportException>(() => Snapshot.CreateAsync(source, _path, TextWriter.Null));

        Assert.Contains("Rating", error.Message);
        Assert.Empty(Directory.GetFiles(fixture.Folder, Path.GetFileName(_path) + "*"));
    }

    [Fact]
    public async Task When_the_old_database_has_other_migrations_Then_nothing_is_written()
    {
        var (_, source) = await SourceAsync();
        source.Migrations = [.. source.Migrations.Where(m => !m.EndsWith("_RecipeBatches", StringComparison.Ordinal))];

        await Assert.ThrowsAsync<ImportException>(() => Snapshot.CreateAsync(source, _path, TextWriter.Null));

        Assert.Empty(Directory.GetFiles(fixture.Folder, Path.GetFileName(_path) + "*"));
    }

    [Fact]
    public void When_azure_sql_is_opened_Then_the_connection_is_encrypted_and_only_selects_are_sent()
    {
        var connection = AzureSqlSource.ConnectionString("sql.example.com", "soapandsoul-db");

        Assert.Contains("Encrypt=True", connection);
        Assert.Contains("Trust Server Certificate=False", connection);
        Assert.DoesNotContain("Password", connection);
        Assert.All([AzureSqlSource.MigrationsSql, AzureSqlSource.TablesSql, AzureSqlSource.CountSql("Recipes"), AzureSqlSource.RowsSql("Recipes")],
            sql => Assert.StartsWith("SELECT ", sql));
    }

    [Theory]
    [InlineData(40613, true)]  // resuming after a pause
    [InlineData(40615, true)]  // the firewall rule is not in effect yet
    [InlineData(42119, false)] // the free allowance is used up
    [InlineData(4060, false)]  // no such database
    public void When_azure_sql_refuses_Then_only_a_passing_reason_is_waited_for(int error, bool waits) =>
        Assert.Equal(waits, AzureSqlSource.WorthWaiting(error) is not null);

    private static List<Guid> Entries(CategoryKey category) =>
        [.. CatalogSeed.Entries.Where(e => e.Category == category).Select(e => e.Id)];

    private async Task<string?> ScalarAsync(string sql)
    {
        await using var connection = await SqliteFile.OpenAsync(_path);
        return (await connection.ScalarAsync(sql))?.ToString();
    }
}
