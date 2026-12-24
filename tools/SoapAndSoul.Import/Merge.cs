using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;

namespace SoapAndSoul.Import;

/// <summary>
/// Writes a new file: the current database plus what <see cref="MergePlan"/> takes from the old one. The input files are only
/// read, and the new file appears only when every check passed.
/// </summary>
internal static class Merge
{
    /// <summary>A table with the columns the app knows, and which of its rows are taken: <c>Key</c> is in the temp table <c>Taken</c>.</summary>
    private sealed record Table(string Name, IReadOnlyList<string> Columns, string Key, string Taken)
    {
        public string List => string.Join(", ", Columns.Select(c => $"\"{c}\""));
        public string IsTaken => $"\"{Key}\" IN (SELECT Id FROM temp.{Taken})";
    }

    private const string TakenIngredients = nameof(TakenIngredients), TakenRecipes = nameof(TakenRecipes),
        TakenBatches = nameof(TakenBatches), TakenSettings = nameof(TakenSettings);

    public static async Task<MergePlan> RunAsync(string oldPath, string currentPath, string mergedPath)
    {
        SqliteFile.RequireWhole(oldPath);
        SqliteFile.RequireWhole(currentPath);
        var partial = mergedPath + ".partial";
        try
        {
            SqliteFile.Delete(partial);
            File.Copy(currentPath, partial);
            await RequireUndamagedAsync(partial);

            await using var db = SqliteFile.Context(partial);
            await using var oldDb = SqliteFile.Context(oldPath);
            await RequireThisSchemaAsync(oldDb, "The copy of the old database", "Make it again with --new-snapshot.");
            await RequireThisSchemaAsync(db, "soap.db", "Check out the commit that production runs.");

            var plan = new MergePlan(await Contents.LoadAsync(oldDb), await Contents.LoadAsync(db));
            await using (var connection = await SqliteFile.OpenAsync(partial))
            {
                await connection.ExecuteAsync("ATTACH $path AS old", ("$path", Path.GetFullPath(oldPath)));
                await connection.ExecuteAsync("ATTACH $path AS before", ("$path", Path.GetFullPath(currentPath)));
                await WriteAsync(connection, Tables(db), plan);
            }
            await Contents.LoadAsync(db); // the app can read every row
            File.Move(partial, mergedPath, overwrite: true);
            return plan;
        }
        finally
        {
            SqliteFile.Delete(partial);
        }
    }

    private static async Task RequireUndamagedAsync(string path)
    {
        try
        {
            await using var connection = await SqliteFile.OpenAsync(path);
            await SqliteFile.UseDeleteJournalAsync(connection);
            if (await SqliteFile.ProblemsAsync(connection) is { Count: > 0 } problems)
                throw new ImportException("soap.db is damaged: " + string.Join("; ", problems), ImportException.DamagedCopy);
        }
        catch (SqliteException e)
        {
            throw new ImportException($"soap.db is damaged: {e.Message}", ImportException.DamagedCopy);
        }
    }

    private static async Task RequireThisSchemaAsync(SoapAndSoulDbContext db, string what, string advice)
    {
        var applied = await db.Database.GetAppliedMigrationsAsync();
        if (!applied.SequenceEqual(db.Database.GetMigrations()))
            throw new ImportException($"{what} has other migrations than this checkout. {advice}");
    }

    private static IReadOnlyList<Table> Tables(SoapAndSoulDbContext db)
    {
        // Parents first: the rows are inserted in this order.
        return
        [
            Of<Ingredient>(nameof(Ingredient.Id), TakenIngredients),
            Of<IngredientPack>(nameof(IngredientPack.IngredientId), TakenIngredients),
            Of<Recipe>(nameof(Recipe.Id), TakenRecipes),
            Of<RecipeItem>(nameof(RecipeItem.RecipeId), TakenRecipes),
            Of<RecipeBatch>(nameof(RecipeBatch.Id), TakenBatches),
            Of<AppSettings>(nameof(AppSettings.Id), TakenSettings),
        ];

        Table Of<T>(string key, string taken)
        {
            var type = db.Model.FindEntityType(typeof(T))!;
            return new(type.GetTableName()!, [.. type.GetProperties().Select(p => p.GetColumnName())], key, taken);
        }
    }

    private static async Task WriteAsync(SqliteConnection connection, IReadOnlyList<Table> tables, MergePlan plan)
    {
        await ListAsync(connection, TakenIngredients, plan.TakenIngredients.Cast<object>());
        await ListAsync(connection, TakenRecipes, plan.AddedRecipes.Cast<object>());
        await ListAsync(connection, TakenBatches, plan.AddedBatches.Cast<object>());
        await ListAsync(connection, TakenSettings, plan.TakesSettings ? [AppSettings.SingleId] : []);

        await using (var transaction = connection.BeginTransaction())
        {
            await connection.ExecuteAsync("PRAGMA defer_foreign_keys = ON"); // the checks below name a broken reference
            // An entry takes the old packs as a whole set, like a save does. Everything else is only added or updated in place.
            await connection.ExecuteAsync($"DELETE FROM main.IngredientPacks WHERE IngredientId IN (SELECT Id FROM temp.{TakenIngredients})");
            foreach (var table in tables)
            {
                // Only an ingredient and the settings can be there already; any other clash is an error that stops the import.
                var update = table.Taken is TakenIngredients or TakenSettings && table.Key == "Id"
                    ? " ON CONFLICT(\"Id\") DO UPDATE SET " + string.Join(", ", table.Columns.Where(c => c != "Id").Select(c => $"\"{c}\" = excluded.\"{c}\""))
                    : "";
                await connection.ExecuteAsync($"INSERT INTO main.\"{table.Name}\" ({table.List}) SELECT {table.List} FROM old.\"{table.Name}\" WHERE {table.IsTaken}{update}");
            }
            var problems = await ProblemsAsync(connection, tables);
            if (problems.Count > 0) throw new ImportException("The result failed its checks, nothing was written: " + string.Join("; ", problems));
            await transaction.CommitAsync();
        }
        await SqliteFile.UseDeleteJournalAsync(connection);
    }

    private static async Task ListAsync(SqliteConnection connection, string name, IEnumerable<object> ids)
    {
        await connection.ExecuteAsync($"CREATE TEMP TABLE {name} (Id PRIMARY KEY)");
        foreach (var id in ids) await connection.ExecuteAsync($"INSERT INTO temp.{name} VALUES ($id)", ("$id", id));
    }

    /// <summary>Compares the result with both inputs as stored, row by row.</summary>
    private static async Task<List<string>> ProblemsAsync(SqliteConnection connection, IReadOnlyList<Table> tables)
    {
        var problems = (await SqliteFile.ProblemsAsync(connection)).ToList();
        foreach (var t in tables)
        {
            await NoneAsync($"{t.Name}: rows of the current database changed",
                $"SELECT {t.List} FROM before.\"{t.Name}\" WHERE NOT {t.IsTaken} EXCEPT SELECT {t.List} FROM main.\"{t.Name}\"");
            await NoneAsync($"{t.Name}: rows that were to be taken are missing",
                $"SELECT {t.List} FROM old.\"{t.Name}\" WHERE {t.IsTaken} EXCEPT SELECT {t.List} FROM main.\"{t.Name}\"");
            await NoneAsync($"{t.Name}: rows from neither database",
                $"SELECT {t.List} FROM main.\"{t.Name}\" EXCEPT SELECT {t.List} FROM before.\"{t.Name}\" EXCEPT SELECT {t.List} FROM old.\"{t.Name}\"");
            if (t.Key == "Id")
                await NoneAsync($"{t.Name}: old rows are missing", $"SELECT Id FROM old.\"{t.Name}\" EXCEPT SELECT Id FROM main.\"{t.Name}\"");
        }
        await NoneAsync("ingredients without exactly one chosen pack", "SELECT IngredientId FROM main.IngredientPacks GROUP BY IngredientId HAVING SUM(IsChosen) <> 1");
        return problems;

        async Task NoneAsync(string problem, string rows)
        {
            var count = (long)(await connection.ScalarAsync($"SELECT COUNT(*) FROM ({rows})"))!;
            if (count > 0) problems.Add($"{problem} ({count})");
        }
    }
}
