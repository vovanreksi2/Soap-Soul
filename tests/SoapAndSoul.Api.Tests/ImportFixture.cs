using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Api.Services;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Import;

namespace SoapAndSoul.Api.Tests;

/// <summary>Two databases with the supplier catalog, seeded one after the other: the old one and the current one.</summary>
public sealed class ImportFixture : IAsyncLifetime
{
    internal string Folder { get; } = Path.Combine(Path.GetTempPath(), "soapandsoul-tests", Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Folder);
        // The old catalog was seeded in autumn, the current one with the move to SQLite.
        await SeedAsync("old", new(2026, 9, 29, 19, 7, 30, TimeSpan.Zero));
        await SeedAsync("current", null);
    }

    private async Task SeedAsync(string name, DateTimeOffset? at)
    {
        var path = Path.Combine(Folder, name + ".db");
        await SqliteFile.CreateAsync(path);
        await using var db = SqliteFile.Context(path);
        await db.Database.MigrateAsync();
        await CatalogSeed.SeedAsync(db);
        if (at is { } then) await db.Ingredients.ExecuteUpdateAsync(s => s.SetProperty(i => i.CreatedAt, then).SetProperty(i => i.UpdatedAt, then));
    }

    public Task DisposeAsync()
    {
        try { Directory.Delete(Folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return Task.CompletedTask;
    }
}

/// <summary>One test's copies of the two databases, and the merge of them.</summary>
internal sealed class ImportCase
{
    private readonly string _folder;

    public ImportCase(ImportFixture fixture)
    {
        _folder = Path.Combine(fixture.Folder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        File.Copy(Path.Combine(fixture.Folder, "old.db"), Old);
        File.Copy(Path.Combine(fixture.Folder, "current.db"), Current);
    }

    public string Old => Path.Combine(_folder, "old.db");
    public string Current => Path.Combine(_folder, "soap.db");
    public string Merged => Path.Combine(_folder, "merged.db");

    public Task<MergePlan> MergeAsync() => Merge.RunAsync(Old, Current, Merged);

    /// <summary>The merged file becomes the current one, as after an upload.</summary>
    public void Deploy() => File.Move(Merged, Current, overwrite: true);

    public static async Task<T> ReadAsync<T>(string path, Func<SoapAndSoulDbContext, Task<T>> read)
    {
        await using var db = SqliteFile.Context(path);
        return await read(db);
    }

    public static async Task WriteAsync(string path, Func<SoapAndSoulDbContext, Task> write)
    {
        await using var db = SqliteFile.Context(path);
        await write(db);
        await db.SaveChangesAsync();
    }

    public static async Task<Ingredient> IngredientAsync(string path, Guid id) =>
        await ReadAsync(path, db => db.Ingredients.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.Id == id));

    public static async Task<Recipe> RecipeAsync(string path, Guid id) =>
        await ReadAsync(path, db => db.Recipes.IgnoreQueryFilters().AsNoTracking().Include(r => r.Items).Include(r => r.Batches).SingleAsync(r => r.Id == id));

    /// <summary>Changes a stored ingredient the way the app does.</summary>
    public static async Task EditAsync(string path, Guid id, Func<IngredientDto, IngredientDto> edit) =>
        await WriteAsync(path, async db =>
        {
            var service = new IngredientService(db);
            Assert.IsType<SaveOutcome<IngredientDto>.Saved>(await service.SaveAsync(edit((await service.GetAsync(id, default))!), default));
        });

    public static async Task SaveAsync(string path, IngredientDto ingredient) =>
        await WriteAsync(path, async db => Assert.IsType<SaveOutcome<IngredientDto>.Saved>(await new IngredientService(db).SaveAsync(ingredient, default)));

    public static async Task SaveAsync(string path, RecipeDto recipe) =>
        await WriteAsync(path, async db => Assert.IsType<SaveOutcome<RecipeDto>.Saved>(await new RecipeService(db).SaveAsync(recipe, default)));

    public static async Task BatchAsync(string path, Guid recipe, Guid batch, int pieces, int? minutes = null) =>
        await WriteAsync(path, async db =>
            Assert.IsType<SaveOutcome<RecipeDto>.Saved>(await new RecipeService(db).RecordBatchAsync(recipe, batch, new BatchRequest(pieces, minutes), default)));

    /// <summary>Every row of every table as stored, to compare whole databases.</summary>
    public static async Task<List<string>> DumpAsync(string path)
    {
        await using var connection = await SqliteFile.OpenAsync(path);
        var rows = new List<string>();
        foreach (var table in await connection.ColumnAsync("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE '\\_\\_EF%' ESCAPE '\\' ORDER BY name"))
        {
            var columns = (await connection.ColumnAsync($"SELECT name FROM pragma_table_info('{table}') ORDER BY name")).Select(c => $"'{c}=' || typeof({c}) || ':' || ifnull({c}, 'null')");
            rows.AddRange((await connection.ColumnAsync($"SELECT {string.Join(" || '; ' || ", columns)} FROM {table}")).Order(StringComparer.Ordinal).Select(r => $"{table}: {r}"));
        }
        return rows;
    }
}
