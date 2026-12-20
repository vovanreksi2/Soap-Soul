using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SoapAndSoul.Api.Services;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

/// <summary>#80: the candle «Декор» is gone (its rows are consumables now) and a candle has no weight.</summary>
public class CandleWeightAndDecorTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private sealed record Row(Guid Id, string Category, string Unit, string Typical, bool Deleted, string? Color)
    {
        public Guid Version { get; } = Guid.NewGuid();
    }

    [Fact]
    public async Task When_a_database_from_before_the_change_is_migrated_Then_decor_becomes_consumables_and_candles_lose_their_weight()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite(connection).Options;
        await using var db = new SoapAndSoulDbContext(options);
        var migrations = db.Database.GetMigrations().ToList();
        var nullable = migrations.Single(m => m.EndsWith("_RecipeWeightNullable", StringComparison.Ordinal));
        await db.GetService<IMigrator>().MigrateAsync(migrations[migrations.IndexOf(nullable) - 1]);

        // Rows as they were: decor in grams (with a colour, typed by hand so its portion could be 0) or in pieces.
        var flowers = new Row(Guid.CreateVersion7(), "Decor", "Gram", "0", false, "#8E6AD8");
        var glitter = new Row(Guid.CreateVersion7(), "Decor", "Piece", "2", false, null);
        var gone = new Row(Guid.CreateVersion7(), "Decor", "Gram", "1", true, "#E7B765");
        var gloves = new Row(Guid.CreateVersion7(), "Tools", "Pair", "1", false, null);
        var wax = new Row(Guid.CreateVersion7(), "Wax", "Gram", "0", false, "#F3EAD9");
        var rows = new[] { flowers, glitter, gone, gloves, wax };
        foreach (var r in rows)
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Ingredients (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Category, Name, Unit, TypicalAmount, UsesPerItem, InStock, ToOrder, Color)
                VALUES ({r.Id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {r.Version}, {r.Deleted}, {r.Category}, {r.Category}, {r.Unit}, {r.Typical}, 1, 1, 0, {r.Color})
                """);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO IngredientPacks (Id, IngredientId, Quantity, Price, IsChosen, IsGone)
                VALUES ({r.Id}, {r.Id}, '50', '180', 1, 0)
                """);
        }
        var candle = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        var plain = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        var deletedCandle = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        var soap = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        var perfume = (Id: Guid.CreateVersion7(), Version: Guid.NewGuid());
        foreach (var (recipe, line, weight, isDeleted) in new[]
        {
            (candle, "Candle", "170", false), (plain, "Candle", "85", false), (deletedCandle, "Candle", "170", true),
            (soap, "Soap", "71", false), (perfume, "Perfume", "30", false),
        })
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Recipes (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Line, Name, Description, Weight, TimeMinutes, BatchSize, IsDraft)
                VALUES ({recipe.Id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {recipe.Version}, {isDeleted}, {line}, {line}, '', {weight}, 30, 4, 0)
                """);
        foreach (var (recipeId, ingredientId, amount, position) in new[]
        {
            (candle.Id, wax.Id, "170", 0), (candle.Id, flowers.Id, "1.5", 1), (candle.Id, gloves.Id, "1", 2),
            (plain.Id, wax.Id, "85", 0), (deletedCandle.Id, glitter.Id, "3", 0), (deletedCandle.Id, gone.Id, "2", 1),
        })
            await db.Database.ExecuteSqlAsync($"INSERT INTO RecipeItems (RecipeId, IngredientId, Amount, Position) VALUES ({recipeId}, {ingredientId}, {amount}, {position})");
        var batch = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO RecipeBatches (Id, CreatedAt, UpdatedAt, Version, IsDeleted, RecipeId, Pieces, PieceWeight, PreviousWeight)
            VALUES ({batch}, '2026-01-02 00:00:00+00:00', '2026-01-02 00:00:00+00:00', {Guid.NewGuid()}, 0, {candle.Id}, 4, '170', '160')
            """);

        await db.Database.MigrateAsync();

        var stored = await db.Ingredients.IgnoreQueryFilters().AsNoTracking().Where(i => rows.Select(r => r.Id).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        // Decor rows are consumables in pieces, deleted ones too: no colour, and a portion of 0 became 1.
        Assert.Equal((CategoryKey.Tools, MeasureUnit.Piece, 1m, (string?)null, false),
            (stored[flowers.Id].Category, stored[flowers.Id].Unit, stored[flowers.Id].TypicalAmount, stored[flowers.Id].Color, stored[flowers.Id].IsDeleted));
        Assert.Equal((CategoryKey.Tools, MeasureUnit.Piece, 2m), (stored[glitter.Id].Category, stored[glitter.Id].Unit, stored[glitter.Id].TypicalAmount));
        Assert.Equal((CategoryKey.Tools, MeasureUnit.Piece, (string?)null, true),
            (stored[gone.Id].Category, stored[gone.Id].Unit, stored[gone.Id].Color, stored[gone.Id].IsDeleted));
        foreach (var r in new[] { flowers, glitter, gone })
            Assert.NotEqual(r.Version, stored[r.Id].Version);
        foreach (var r in new[] { gloves, wax })
            Assert.Equal(r.Version, stored[r.Id].Version);
        Assert.Equal((MeasureUnit.Pair, CategoryKey.Tools), (stored[gloves.Id].Unit, stored[gloves.Id].Category));
        Assert.Equal("#F3EAD9", stored[wax.Id].Color);
        Assert.All(stored.Values, i => Assert.Equal((50m, 180m), (Assert.Single(i.Packs).Quantity, i.Packs[0].Price))); // packs keep their numbers
        Assert.All(new[] { flowers, glitter, gone }, r => Assert.True(IngredientValidator.Validate(stored[r.Id].ToDto()).IsValid));

        // The Recipes table was rebuilt for the nullable weight: its items and batches survive, amounts unchanged.
        var items = await db.Set<RecipeItem>().IgnoreQueryFilters().AsNoTracking().ToListAsync();
        Assert.Equal(6, items.Count);
        Assert.Equal(1.5m, items.Single(i => i.RecipeId == candle.Id && i.IngredientId == flowers.Id).Amount);
        Assert.Equal(3m, items.Single(i => i.RecipeId == deletedCandle.Id && i.IngredientId == glitter.Id).Amount);
        var storedBatch = await db.RecipeBatches.IgnoreQueryFilters().AsNoTracking().SingleAsync(b => b.Id == batch);
        Assert.Equal((candle.Id, 4, 170m), (storedBatch.RecipeId, storedBatch.Pieces, storedBatch.PieceWeight));

        var recipes = await db.Recipes.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(r => r.Id);
        foreach (var r in new[] { candle, plain, deletedCandle })
        {
            Assert.Null(recipes[r.Id].Weight);
            Assert.NotEqual(r.Version, recipes[r.Id].Version);
            Assert.True(recipes[r.Id].UpdatedAt > new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        }
        Assert.Equal((71m, soap.Version), (recipes[soap.Id].Weight, recipes[soap.Id].Version));
        Assert.Equal((30m, perfume.Version), (recipes[perfume.Id].Weight, recipes[perfume.Id].Version));

        // A device holding the copy from before gets a 409 with the new one; the new version saves.
        var service = new RecipeService(db);
        var current = (await service.GetAsync(candle.Id, CancellationToken.None))!;
        Assert.Null(current.Weight);
        Assert.Equal(3, current.Items.Count);
        var stale = await service.SaveAsync(current with { Version = candle.Version, Weight = 170 }, CancellationToken.None);
        Assert.Null(Assert.IsType<SaveOutcome<RecipeDto>.Conflict>(stale).Current.Weight);
        db.ChangeTracker.Clear();
        var saved = Assert.IsType<SaveOutcome<RecipeDto>.Saved>(await service.SaveAsync(current with { Name = "Свічка" }, CancellationToken.None));
        Assert.Equal(3, saved.Value.Items.Count);
        db.ChangeTracker.Clear();
        var ingredients = new IngredientService(db);
        var moved = (await ingredients.GetAsync(flowers.Id, CancellationToken.None))!;
        Assert.IsType<SaveOutcome<IngredientDto>.Conflict>(await ingredients.SaveAsync(moved with { Version = flowers.Version }, CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.IsType<SaveOutcome<IngredientDto>.Saved>(await ingredients.SaveAsync(moved with { Name = "Сухоцвіти" }, CancellationToken.None));
    }

    [Fact]
    public async Task When_a_candle_recipe_is_saved_with_a_weight_Then_none_is_kept_while_soap_keeps_its_own()
    {
        var candle = await _http.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка")) with { Weight = 170 });
        var soap = await _http.SaveAsync(Recipe(CosmeticLine.Soap, Unique("Мило")) with { Weight = 71 });
        var noWeight = await _http.SaveAsync(Recipe(CosmeticLine.Soap, Unique("Мило без ваги")) with { Weight = null });

        Assert.Null(candle.Weight);
        Assert.Null((await _http.GetFromJsonAsync<RecipeDto>($"/api/recipes/{candle.Id}"))!.Weight);
        Assert.Equal(71, soap.Weight);
        Assert.Equal(0, noWeight.Weight);
    }

    [Fact]
    public async Task When_a_candle_batch_carries_a_weight_Then_the_recipe_keeps_none_and_the_batch_writes_none()
    {
        var candle = await _http.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка")));
        var batchId = Guid.CreateVersion7();

        var res = await _http.PutAsJsonAsync($"/api/recipes/{candle.Id}/batches/{batchId}", new BatchRequest(4, PieceWeight: 150));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var after = (await res.Content.ReadFromJsonAsync<RecipeDto>())!;

        Assert.Null(after.Weight);
        Assert.Equal(candle.Version, after.Version); // nothing in the recipe changed
        var batch = await factory.WithDbAsync(db => db.RecipeBatches.AsNoTracking().SingleAsync(b => b.Id == batchId));
        Assert.Equal((4, (decimal?)null, (decimal?)null), (batch.Pieces, batch.PieceWeight, batch.PreviousWeight));
        var undone = await _http.DeleteAsync($"/api/recipes/{candle.Id}/batches/{batchId}");
        Assert.Null((await undone.Content.ReadFromJsonAsync<RecipeDto>())!.Weight);
    }

    [Fact]
    public async Task When_a_deleted_ingredient_of_the_removed_decor_is_restored_Then_it_is_not_found_and_stays_deleted()
    {
        var id = Guid.CreateVersion7();
        await factory.WithDbAsync(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO Ingredients (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Category, Name, Unit, TypicalAmount, UsesPerItem, InStock, ToOrder)
            VALUES ({id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {Guid.NewGuid()}, 1, 'Decor', {Unique("Декор")}, 'Gram', '1', 1, 1, 0)
            """));

        var res = await _http.PostAsync($"/api/ingredients/{id}/restore", null);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.True(await factory.WithDbAsync(db => db.Ingredients.IgnoreQueryFilters().Where(i => i.Id == id).Select(i => i.IsDeleted).SingleAsync()));
    }
}
