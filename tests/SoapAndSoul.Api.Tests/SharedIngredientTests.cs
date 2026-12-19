using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

/// <summary>Ingredients belong to their category; every line that uses the category lists and can use them.</summary>
public class SharedIngredientTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<List<IngredientDto>> ListAsync(CosmeticLine line) =>
        (await _http.GetFromJsonAsync<List<IngredientDto>>($"/api/ingredients?line={line}"))!;

    private async Task<RecipeDto> GetAsync(Guid id) => (await _http.GetFromJsonAsync<RecipeDto>($"/api/recipes/{id}"))!;

    [Fact]
    public async Task When_an_undefined_line_is_listed_Then_it_is_rejected()
    {
        var response = await _http.GetAsync("/api/ingredients?line=7");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_ingredients_are_listed_Then_each_line_has_the_ingredients_of_its_categories()
    {
        var fragrance = await _http.SaveAsync(Fragrance(Unique("Спільна запашка")));
        var packaging = await _http.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.Packaging, Unique("Коробка"), MeasureUnit.Piece, 1, Packs(50, 400), null, 1, null));
        var candleFragrance = await _http.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Свічкова запашка"), MeasureUnit.Gram, 14));
        var bottle = await _http.SaveAsync(Bottle(Unique("Флакон")));

        var soap = (await ListAsync(CosmeticLine.Soap)).Select(i => i.Id).ToHashSet();
        var perfume = (await ListAsync(CosmeticLine.Perfume)).Select(i => i.Id).ToHashSet();
        var candle = (await ListAsync(CosmeticLine.Candle)).Select(i => i.Id).ToHashSet();

        Assert.Contains(fragrance.Id, soap);
        Assert.Contains(fragrance.Id, perfume);
        Assert.DoesNotContain(fragrance.Id, candle);
        Assert.Contains(packaging.Id, soap);
        Assert.Contains(packaging.Id, candle);
        Assert.DoesNotContain(packaging.Id, perfume);
        Assert.Contains(candleFragrance.Id, candle);
        Assert.DoesNotContain(candleFragrance.Id, soap);
        Assert.DoesNotContain(candleFragrance.Id, perfume);
        Assert.Contains(bottle.Id, perfume);
        Assert.DoesNotContain(bottle.Id, soap);
    }

    [Fact]
    public async Task When_gloves_are_made_in_pairs_Then_every_line_lists_them_and_saves_them_in_a_recipe()
    {
        var gloves = await _http.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.Tools, Unique("Рукавички"), MeasureUnit.Pair, 2, Packs(100, 250), null, 1, null));

        foreach (var line in Categories.Lines.Select(l => l.Line))
        {
            Assert.Contains(gloves.Id, (await ListAsync(line)).Select(i => i.Id));
            var saved = await _http.SaveAsync(Recipe(line, Unique("Рецепт"), new RecipeItemDto(gloves.Id, 2)));
            Assert.Equal(gloves.Id, Assert.Single(saved.Items).IngredientId);
        }
    }

    [Fact]
    public async Task When_a_consumable_is_saved_in_grams_Then_it_is_rejected()
    {
        var gloves = new IngredientDto(Guid.CreateVersion7(), CategoryKey.Tools, Unique("Рукавички"), MeasureUnit.Gram, 2, Packs(100, 250), null, 1, null);

        var response = await _http.PutAsJsonAsync($"/api/ingredients/{gloves.Id}", gloves);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_a_shared_ingredient_is_edited_Then_the_other_line_sees_the_same_version_and_stock()
    {
        var fragrance = await _http.SaveAsync(Fragrance(Unique("Спільна для двох")));

        var edited = await _http.SaveAsync(fragrance with { InStock = false });

        var inPerfume = (await ListAsync(CosmeticLine.Perfume)).Single(i => i.Id == fragrance.Id);
        var inSoap = (await ListAsync(CosmeticLine.Soap)).Single(i => i.Id == fragrance.Id);
        AssertSame(edited, inPerfume);
        AssertSame(edited, inSoap);
    }

    [Fact]
    public async Task When_a_soap_fragrance_is_used_in_a_perfume_recipe_Then_it_is_saved_and_a_candle_fragrance_is_rejected()
    {
        var fragrance = await _http.SaveAsync(Fragrance(Unique("Ваніль")));
        var candleFragrance = await _http.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Свічкова"), MeasureUnit.Gram, 14));
        var perfume = Recipe(CosmeticLine.Perfume, Unique("Парфум"), new RecipeItemDto(fragrance.Id, 20));
        var soap = Recipe(CosmeticLine.Soap, Unique("Мило"), new RecipeItemDto(candleFragrance.Id, 14));

        var saved = await _http.SaveAsync(perfume);
        var rejected = await _http.PutAsJsonAsync($"/api/recipes/{soap.Id}", soap);

        Assert.Equal(fragrance.Id, Assert.Single(saved.Items).IngredientId);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var errors = (await rejected.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors["Items"];
        Assert.Contains($"«{candleFragrance.Name}» не підходить для цієї лінії.", errors);
    }

    [Fact]
    public async Task When_a_shared_ingredient_is_deleted_and_restored_Then_the_recipes_of_both_lines_lose_and_get_back_its_place()
    {
        var fragrance = await _http.SaveAsync(Fragrance(Unique("Спільна видалена")));
        var soap = await _http.SaveAsync(Recipe(CosmeticLine.Soap, Unique("Мило"), new RecipeItemDto(fragrance.Id, 12)));
        var perfume = await _http.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Парфум"), new RecipeItemDto(fragrance.Id, 30)));

        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync($"/api/ingredients/{fragrance.Id}")).StatusCode);

        Assert.Empty((await GetAsync(soap.Id)).Items);
        Assert.Empty((await GetAsync(perfume.Id)).Items);
        Assert.DoesNotContain(await ListAsync(CosmeticLine.Perfume), i => i.Id == fragrance.Id);

        Assert.Equal(HttpStatusCode.OK, (await _http.PostAsync($"/api/ingredients/{fragrance.Id}/restore", null)).StatusCode);

        Assert.Equal(12, Assert.Single((await GetAsync(soap.Id)).Items).Amount);
        Assert.Equal(30, Assert.Single((await GetAsync(perfume.Id)).Items).Amount);
        Assert.Contains(await ListAsync(CosmeticLine.Soap), i => i.Id == fragrance.Id);
    }

    [Fact]
    public async Task When_the_catalog_is_seeded_again_Then_nothing_is_added_and_the_shared_fragrances_stay_one_row_each()
    {
        await using var seeded = new ApiFactory { SeedCatalog = true };
        var http = seeded.CreateClient();
        var perfume = await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Perfume");
        var soap = await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");

        var added = await seeded.WithDbAsync(db => CatalogSeed.SeedAsync(db));

        Assert.Equal(0, added);
        Assert.Equal(CatalogSeed.Entries.Count(e => e.Category == CategoryKey.Fragrance), perfume!.Count(i => i.Category == CategoryKey.Fragrance));
        Assert.Equal(perfume!.Where(i => i.Category == CategoryKey.Fragrance).Select(i => i.Id).Order(),
            soap!.Where(i => i.Category == CategoryKey.Fragrance).Select(i => i.Id).Order());
    }

    [Fact]
    public async Task When_a_database_from_before_shared_categories_is_migrated_Then_candle_fragrances_are_re_keyed_and_nothing_else_is_lost()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite(connection).Options;
        await using var db = new SoapAndSoulDbContext(options);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var shared = migrations.Single(m => m.EndsWith("_IngredientsSharedByCategory", StringComparison.Ordinal));
        await migrator.MigrateAsync(migrations[migrations.IndexOf(shared) - 1]);

        // Rows as they were: every ingredient had a line; the candle fragrance shared the soap and perfume key.
        var rows = new (Guid Id, string Line, string Category, bool Deleted)[]
        {
            (Guid.CreateVersion7(), "Candle", "Fragrance", false),
            (Guid.CreateVersion7(), "Candle", "Fragrance", true),
            (Guid.CreateVersion7(), "Soap", "Fragrance", false),
            (Guid.CreateVersion7(), "Perfume", "Fragrance", true),
            (Guid.CreateVersion7(), "Candle", "Packaging", false),
            (Guid.CreateVersion7(), "Candle", "Wax", false),
        };
        foreach (var (id, line, category, deleted) in rows)
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Ingredients (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Line, Category, Name, Unit, TypicalAmount, UsesPerItem, InStock)
                VALUES ({id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {Guid.NewGuid()}, {deleted}, {line}, {category}, {"Запашка"}, 'Gram', '3', 1, 1)
                """);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO IngredientPacks (Id, IngredientId, Quantity, Price, IsChosen, IsGone) VALUES ({id}, {id}, '100', '240', 1, 0)
                """);
        }
        var recipeId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO Recipes (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Line, Name, Description, Weight, TimeMinutes, BatchSize, IsDraft)
            VALUES ({recipeId}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {Guid.NewGuid()}, 0, 'Candle', 'Свічка', '', '170', 25, 1, 1)
            """);
        await db.Database.ExecuteSqlAsync($"INSERT INTO RecipeItems (RecipeId, IngredientId, Amount, Position) VALUES ({recipeId}, {rows[0].Id}, '14', 0)");

        await db.Database.MigrateAsync();

        var stored = await db.Ingredients.IgnoreQueryFilters().Where(i => rows.Select(r => r.Id).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        Assert.Equal(CategoryKey.CandleFragrance, stored[rows[0].Id].Category);
        Assert.Equal(CategoryKey.CandleFragrance, stored[rows[1].Id].Category); // deleted rows too
        Assert.True(stored[rows[1].Id].IsDeleted);
        Assert.Equal(CategoryKey.Fragrance, stored[rows[2].Id].Category);
        Assert.Equal(CategoryKey.Fragrance, stored[rows[3].Id].Category);
        Assert.Equal(CategoryKey.Packaging, stored[rows[4].Id].Category);
        Assert.Equal(CategoryKey.Wax, stored[rows[5].Id].Category);
        Assert.All(stored.Values, i => Assert.Equal(240, Assert.Single(i.Packs).Price));
        var item = await db.Set<SoapAndSoul.Data.Entities.RecipeItem>().SingleAsync(i => i.RecipeId == recipeId);
        Assert.Equal((rows[0].Id, 14m), (item.IngredientId, item.Amount));
    }

    private async Task<McpClient> ConnectAsync()
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(_http.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
            _http, ownsHttpClient: false);
        return await McpClient.CreateAsync(transport);
    }

    private static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));

    [Fact]
    public async Task When_mcp_adds_a_soap_fragrance_to_a_perfume_recipe_Then_it_is_added_and_a_foreign_one_is_refused_with_the_lines_it_belongs_to()
    {
        await using var mcp = await ConnectAsync();
        var fragrance = await _http.SaveAsync(Fragrance(Unique("Мускус MCP")));
        var candleFragrance = await _http.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Свічка MCP"), MeasureUnit.Gram, 14));
        var perfume = await _http.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Парфум MCP")));

        var ok = await mcp.CallToolAsync("add_recipe_ingredient", new Dictionary<string, object?>
            { ["recipeId"] = perfume.Id, ["ingredientId"] = fragrance.Id, ["amount"] = 20 });
        var refused = await mcp.CallToolAsync("add_recipe_ingredient", new Dictionary<string, object?>
            { ["recipeId"] = perfume.Id, ["ingredientId"] = candleFragrance.Id });

        Assert.True(ok.IsError != true, Text(ok));
        Assert.Equal(20, Assert.Single((await GetAsync(perfume.Id)).Items).Amount);
        Assert.True(refused.IsError);
        Assert.Contains("CandleFragrance", Text(refused));
        Assert.Contains("cannot be used in the Perfume line", Text(refused));
        Assert.Contains("Candle", Text(refused));
    }

    [Fact]
    public async Task When_mcp_lists_categories_and_ingredients_Then_they_name_the_lines_that_use_them()
    {
        await using var mcp = await ConnectAsync();
        var fragrance = await _http.SaveAsync(Fragrance(Unique("Список MCP")));

        var categories = System.Text.Json.JsonDocument.Parse(Text(await mcp.CallToolAsync("list_categories", new Dictionary<string, object?> { ["line"] = "Perfume" }))).RootElement;
        var ingredients = System.Text.Json.JsonDocument.Parse(Text(await mcp.CallToolAsync("list_ingredients", new Dictionary<string, object?> { ["line"] = "Perfume", ["search"] = fragrance.Name }))).RootElement;

        var category = categories.EnumerateArray().Single(c => c.GetProperty("key").GetString() == "Fragrance");
        Assert.Equal(["Soap", "Perfume"], category.GetProperty("lines").EnumerateArray().Select(l => l.GetString()));
        Assert.Equal(["Soap", "Perfume"], ingredients.EnumerateArray().Single().GetProperty("lines").EnumerateArray().Select(l => l.GetString()));
    }
}
