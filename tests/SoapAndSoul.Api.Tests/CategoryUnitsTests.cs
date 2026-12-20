using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SoapAndSoul.Api.Services;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Costing;

namespace SoapAndSoul.Api.Tests;

/// <summary>#77 (the units of the categories, with the data step) and #82 («Додаткові матеріали»).</summary>
public class CategoryUnitsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private sealed record Row(Guid Id, string Category, string Unit, string Typical, bool Deleted, string? Site = null)
    {
        public Guid Version { get; } = Guid.NewGuid();
    }

    [Fact]
    public async Task When_a_database_from_before_the_unit_change_is_migrated_Then_extracts_and_candle_dyes_in_drops_become_ml_and_grams_with_their_amounts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite(connection).Options;
        await using var db = new SoapAndSoulDbContext(options);
        var migrations = db.Database.GetMigrations().ToList();
        var units = migrations.Single(m => m.EndsWith("_CategoryUnits", StringComparison.Ordinal));
        await db.GetService<IMigrator>().MigrateAsync(migrations[migrations.IndexOf(units) - 1]);

        // Rows as they were: an extract and a candle dye could be in drops (their packs in ml, as every drop is bought).
        var extract = new Row(Guid.CreateVersion7(), "Extract", "Drop", "3", false, "aromasoap.com.ua");
        var dye = new Row(Guid.CreateVersion7(), "Dye", "Drop", "20", false);
        var deleted = new Row(Guid.CreateVersion7(), "Extract", "Drop", "3", true);
        var extractInMl = new Row(Guid.CreateVersion7(), "Extract", "Milliliter", "3", false);
        var pigment = new Row(Guid.CreateVersion7(), "Pigment", "Drop", "3", false);
        var fragrance = new Row(Guid.CreateVersion7(), "Fragrance", "Drop", "15", false);
        var rows = new[] { extract, dye, deleted, extractInMl, pigment, fragrance };
        var refreshed = new DateTimeOffset(2026, 9, 29, 0, 0, 0, TimeSpan.Zero);
        foreach (var r in rows)
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Ingredients (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Category, Name, Unit, TypicalAmount, UsesPerItem, InStock, ToOrder)
                VALUES ({r.Id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {r.Version}, {r.Deleted}, {r.Category}, {r.Category}, {r.Unit}, {r.Typical}, 1, 1, 0)
                """);
            string? url = r.Site is null ? null : "https://www.aromasoap.com.ua/ua/ekstrakty/chamomile.html";
            DateTimeOffset? at = r.Site is null ? null : refreshed;
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO IngredientPacks (Id, IngredientId, Quantity, Price, IsChosen, Site, SourceUrl, RefreshedAt, IsGone)
                VALUES ({r.Id}, {r.Id}, '10', '150', 1, {r.Site}, {url}, {at}, 0)
                """);
        }
        var soap = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        var candle = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        var perfume = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        var gone = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        foreach (var (recipe, line, isDeleted) in new[] { (soap, "Soap", false), (candle, "Candle", false), (perfume, "Perfume", false), (gone, "Soap", true) })
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Recipes (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Line, Name, Description, Weight, TimeMinutes, BatchSize, IsDraft)
                VALUES ({recipe.Id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {recipe.Version}, {isDeleted}, {line}, {line}, '', '100', 30, 1, 1)
                """);
        foreach (var (recipeId, ingredientId, amount) in new[]
        {
            (soap.Id, extract.Id, "3"), (soap.Id, extractInMl.Id, "2"), (soap.Id, pigment.Id, "4"),
            (candle.Id, dye.Id, "7"), (perfume.Id, fragrance.Id, "40"), (gone.Id, deleted.Id, "6"),
        })
            await db.Database.ExecuteSqlAsync($"INSERT INTO RecipeItems (RecipeId, IngredientId, Amount, Position) VALUES ({recipeId}, {ingredientId}, {amount}, 0)");

        await db.Database.MigrateAsync();

        var stored = await db.Ingredients.IgnoreQueryFilters().AsNoTracking().Where(i => rows.Select(r => r.Id).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        Assert.Equal((MeasureUnit.Milliliter, 0.15m), (stored[extract.Id].Unit, stored[extract.Id].TypicalAmount));
        Assert.Equal((MeasureUnit.Gram, 1m), (stored[dye.Id].Unit, stored[dye.Id].TypicalAmount));
        Assert.Equal((MeasureUnit.Milliliter, 0.15m, true), (stored[deleted.Id].Unit, stored[deleted.Id].TypicalAmount, stored[deleted.Id].IsDeleted));
        Assert.Equal((MeasureUnit.Milliliter, 3m), (stored[extractInMl.Id].Unit, stored[extractInMl.Id].TypicalAmount));
        Assert.Equal((MeasureUnit.Drop, 3m), (stored[pigment.Id].Unit, stored[pigment.Id].TypicalAmount)); // soap pigments keep drops
        Assert.Equal((MeasureUnit.Drop, 15m), (stored[fragrance.Id].Unit, stored[fragrance.Id].TypicalAmount)); // and fragrances too
        foreach (var r in new[] { extract, dye, deleted })
            Assert.NotEqual(r.Version, stored[r.Id].Version);
        foreach (var r in new[] { extractInMl, pigment, fragrance })
            Assert.Equal(r.Version, stored[r.Id].Version);
        // Packs are untouched: the quantity already was in ml, and a site pack keeps its source.
        Assert.All(stored.Values, i => Assert.Equal((10m, 150m), (Assert.Single(i.Packs).Quantity, i.Packs[0].Price)));
        var sitePack = stored[extract.Id].Packs[0];
        Assert.Equal(("aromasoap.com.ua", "https://www.aromasoap.com.ua/ua/ekstrakty/chamomile.html", refreshed),
            (sitePack.Site, sitePack.SourceUrl, sitePack.RefreshedAt));

        var amounts = await db.Set<RecipeItem>().IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(i => (i.RecipeId, i.IngredientId), i => i.Amount);
        Assert.Equal(0.15m, amounts[(soap.Id, extract.Id)]);
        Assert.Equal(2m, amounts[(soap.Id, extractInMl.Id)]);
        Assert.Equal(4m, amounts[(soap.Id, pigment.Id)]);
        Assert.Equal(0.35m, amounts[(candle.Id, dye.Id)]);
        Assert.Equal(40m, amounts[(perfume.Id, fragrance.Id)]);
        Assert.Equal(0.3m, amounts[(gone.Id, deleted.Id)]);
        var versions = await db.Recipes.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Version);
        Assert.NotEqual(soap.Version, versions[soap.Id]);
        Assert.NotEqual(candle.Version, versions[candle.Id]);
        Assert.NotEqual(gone.Version, versions[gone.Id]);
        Assert.Equal(perfume.Version, versions[perfume.Id]);
        // The client orders copies by UpdatedAt: every converted recipe and ingredient is newer than the old copy.
        var old = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.All(new[] { soap.Id, candle.Id, gone.Id }, id => Assert.True(db.Recipes.IgnoreQueryFilters().AsNoTracking().Single(r => r.Id == id).UpdatedAt > old));
        Assert.All(new[] { extract.Id, dye.Id, deleted.Id }, id => Assert.True(stored[id].UpdatedAt > old));
        Assert.Equal(old, db.Recipes.IgnoreQueryFilters().AsNoTracking().Single(r => r.Id == perfume.Id).UpdatedAt);

        // The cost stays: 7 drops of a dye bought 10 ml for 150 грн cost what 0.35 г of 10 г for 150 грн does.
        var recipes = new RecipeService(db);
        var ingredients = new IngredientService(db);
        var candleRecipe = (await recipes.GetAsync(candle.Id, CancellationToken.None))!;
        var dyeNow = (await ingredients.GetAsync(dye.Id, CancellationToken.None))!;
        Assert.Equal(150m / (10 * Units.DropsPerMilliliter) * 7, CostCalculator.RecipeCost(candleRecipe, id => id == dye.Id ? dyeNow : null));

        // A device holding the copy from before gets a 409 with the converted one; the new version saves (as EF writes it).
        var stale = await recipes.SaveAsync(candleRecipe with { Version = candle.Version, Name = "Свічка" }, CancellationToken.None);
        Assert.Equal(0.35m, Assert.Single(Assert.IsType<SaveOutcome<RecipeDto>.Conflict>(stale).Current.Items).Amount);
        db.ChangeTracker.Clear();
        Assert.IsType<SaveOutcome<RecipeDto>.Saved>(await recipes.SaveAsync(candleRecipe with { Name = "Свічка" }, CancellationToken.None));
        db.ChangeTracker.Clear();
        var extractNow = (await ingredients.GetAsync(extract.Id, CancellationToken.None))!;
        Assert.IsType<SaveOutcome<IngredientDto>.Conflict>(await ingredients.SaveAsync(extractNow with { Version = extract.Version }, CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.IsType<SaveOutcome<IngredientDto>.Saved>(await ingredients.SaveAsync(extractNow with { Name = "Екстракт" }, CancellationToken.None));
    }

    private async Task<McpClient> ConnectAsync()
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(_http.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
            _http, ownsHttpClient: false);
        return await McpClient.CreateAsync(transport);
    }

    [Fact]
    public async Task When_mcp_lists_the_soap_categories_Then_additional_materials_come_before_packaging_optional_in_pieces()
    {
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("list_categories", new Dictionary<string, object?> { ["line"] = "Soap" });
        var categories = JsonDocument.Parse(string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text))).RootElement.EnumerateArray().ToList();
        var keys = categories.Select(c => c.GetProperty("key").GetString()).ToList();

        Assert.Equal(keys.IndexOf("Packaging") - 1, keys.IndexOf("AdditionalMaterials"));
        var materials = categories.Single(c => c.GetProperty("key").GetString() == "AdditionalMaterials");
        Assert.Equal("Додаткові матеріали", materials.GetProperty("label").GetString());
        Assert.Equal(["Piece"], materials.GetProperty("units").EnumerateArray().Select(u => u.GetString()));
        Assert.Equal(["Soap"], materials.GetProperty("lines").EnumerateArray().Select(l => l.GetString()));
        Assert.False(materials.GetProperty("required").GetBoolean());
        Assert.False(materials.GetProperty("hasColor").GetBoolean());
        var extract = categories.Single(c => c.GetProperty("key").GetString() == "Extract");
        Assert.Equal(["Milliliter", "Gram"], extract.GetProperty("units").EnumerateArray().Select(u => u.GetString()));
        Assert.False(extract.GetProperty("required").GetBoolean());
    }
}
