using System.Text;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Import;
using static SoapAndSoul.Api.Tests.ImportCase;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

/// <summary>#111: the old data goes into the current database; nothing entered there is overwritten.</summary>
public class ImportMergeTests(ImportFixture fixture) : IClassFixture<ImportFixture>
{
    private readonly ImportCase _case = new(fixture);

    private static Guid Entry(CategoryKey category, int index = 0) => CatalogSeed.Entries.Where(e => e.Category == category).ElementAt(index).Id;

    private static RecipeItemDto Item(Guid ingredient, decimal amount) => new(ingredient, amount);

    /// <summary>What «Ціни з сайтів» does to an entry whose price changed: a new price, version and date, and a new size.</summary>
    private static Task RefreshPriceAsync(string path, Guid id) => WriteAsync(path, async db =>
    {
        var ingredient = await db.Ingredients.SingleAsync(i => i.Id == id);
        var now = DateTimeOffset.UtcNow;
        var pack = ingredient.Packs.Single();
        (pack.Price, pack.RefreshedAt) = (pack.Price + 5, now);
        ingredient.Packs.Add(new IngredientPack { Id = Guid.CreateVersion7(), IngredientId = id, Quantity = 777, Price = 9, Site = pack.Site, SourceUrl = pack.SourceUrl, RefreshedAt = now });
        (ingredient.UpdatedAt, ingredient.Version) = (now, Guid.NewGuid());
    });

    /// <summary>A product a refresh found on the site; the same page gives the same id in both databases.</summary>
    private static Task AddProductAsync(string path, Guid id, string name, DateTimeOffset at) => WriteAsync(path, db =>
    {
        db.Ingredients.Add(new Ingredient
        {
            Id = id, Category = CategoryKey.Pigment, Name = name, Unit = MeasureUnit.Drop, TypicalAmount = 3, InStock = false, CreatedAt = at, UpdatedAt = at, Version = Guid.NewGuid(),
            Packs = [new IngredientPack { Id = id, IngredientId = id, Quantity = 10, Price = 50, IsChosen = true, Site = CatalogSeed.Site, SourceUrl = "https://www.aromasoap.com.ua/ua/new.html", RefreshedAt = at }],
        });
        return Task.CompletedTask;
    });

    private static async Task AssertSameRowAsync(string expected, string actual, Guid id)
    {
        var (a, b) = (await IngredientAsync(expected, id), await IngredientAsync(actual, id));
        AssertSame(a.ToDto(), b.ToDto());
        Assert.Equal((a.CreatedAt, a.UpdatedAt, a.Version, a.IsDeleted), (b.CreatedAt, b.UpdatedAt, b.Version, b.IsDeleted));
    }

    [Fact]
    public async Task When_nobody_touched_a_catalog_entry_Then_it_takes_the_old_state_with_the_old_packs()
    {
        var (stocked, repriced, deleted) = (Entry(CategoryKey.Mold), Entry(CategoryKey.Mold, 1), Entry(CategoryKey.Mold, 2));
        await EditAsync(_case.Old, stocked, i => i with { InStock = true, Name = "Моя форма", Packs = [.. i.Packs, new PackDto(Guid.CreateVersion7(), 5, 170, false)] });
        await EditAsync(_case.Old, repriced, i => i with { ToOrder = true });
        await WriteAsync(_case.Old, async db => (await db.Ingredients.SingleAsync(i => i.Id == deleted)).IsDeleted = true);
        await RefreshPriceAsync(_case.Current, repriced);

        var plan = await _case.MergeAsync();

        foreach (var id in new[] { stocked, repriced, deleted }) await AssertSameRowAsync(_case.Old, _case.Merged, id);
        Assert.Equal(2, (await IngredientAsync(_case.Merged, stocked)).Packs.Count);
        Assert.Empty(plan.KeptIngredients);
        Assert.Contains("Моя форма: name Моя форма, state in stock", Report.Full(plan));
    }

    [Fact]
    public async Task When_an_entry_was_changed_in_the_current_database_Then_it_stays_and_the_old_values_are_reported()
    {
        var ids = Enumerable.Range(0, 6).Select(i => Entry(CategoryKey.Mold, i)).ToList();
        foreach (var id in ids) await EditAsync(_case.Old, id, i => i with { Capacity = 999 });
        await EditAsync(_case.Current, ids[0], i => i with { InStock = true });
        await EditAsync(_case.Current, ids[1], i => i with { ToOrder = true });
        await EditAsync(_case.Current, ids[2], i => i with { Name = "Нова назва" });
        await EditAsync(_case.Current, ids[3], i => i with { Packs = [i.Packs[0] with { Price = 1 }] });
        await EditAsync(_case.Current, ids[4], i => i with { Packs = [i.Packs[0] with { Chosen = false }, new PackDto(Guid.CreateVersion7(), 3, 100, true, i.Packs[0].Source)] });
        await WriteAsync(_case.Current, async db => (await db.Ingredients.SingleAsync(i => i.Id == ids[5])).IsDeleted = true);

        var plan = await _case.MergeAsync();

        foreach (var id in ids) await AssertSameRowAsync(_case.Current, _case.Merged, id);
        Assert.Equal(ids.Order(), plan.KeptIngredients.Select(k => k.Current.Id).Order());
        Assert.Contains("- [Mold] Нова назва", Report.Full(plan));
        Assert.Contains("capacity: old 999, stays", Report.Full(plan));
    }

    [Fact]
    public async Task When_a_new_recipe_uses_an_entry_that_was_deleted_or_measured_otherwise_Then_the_entry_stays()
    {
        var (deleted, measured, plain) = (Entry(CategoryKey.Extract), Entry(CategoryKey.Extract, 1), Entry(CategoryKey.Extract, 2));
        await WriteAsync(_case.Old, async db => (await db.Ingredients.SingleAsync(i => i.Id == deleted)).IsDeleted = true);
        await EditAsync(_case.Old, measured, i => i with { Unit = MeasureUnit.Gram });
        await EditAsync(_case.Old, plain, i => i with { InStock = true });
        var recipe = Recipe(Unique("Нове мило"), Item(deleted, 1), Item(measured, 2), Item(plain, 3));
        await SaveAsync(_case.Current, recipe);

        var plan = await _case.MergeAsync();

        Assert.Equal(new[] { deleted, measured }.Order(), plan.KeptIngredients.Select(k => k.Current.Id).Order());
        await AssertSameRowAsync(_case.Current, _case.Merged, deleted);
        await AssertSameRowAsync(_case.Current, _case.Merged, measured);
        await AssertSameRowAsync(_case.Old, _case.Merged, plain);
    }

    [Fact]
    public async Task When_a_refresh_added_the_same_product_to_both_Then_only_an_unsaved_one_takes_the_old_state()
    {
        var (old, now) = (new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero), DateTimeOffset.UtcNow);
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();
        foreach (var id in ids) await AddProductAsync(_case.Old, id, "Барвник", old);
        await AddProductAsync(_case.Current, ids[0], "Барвник", now);
        await AddProductAsync(_case.Current, ids[1], "Барвник", now);
        await EditAsync(_case.Current, ids[1], i => i with { TypicalAmount = 8 });
        // A device that still showed the old data saved the product before the current database knew it: a new row with equal dates.
        var shown = (await IngredientAsync(_case.Old, ids[2])).ToDto();
        await SaveAsync(_case.Current, shown with { TypicalAmount = 8 });

        var plan = await _case.MergeAsync();

        await AssertSameRowAsync(_case.Old, _case.Merged, ids[0]);
        await AssertSameRowAsync(_case.Current, _case.Merged, ids[1]);
        await AssertSameRowAsync(_case.Current, _case.Merged, ids[2]);
        Assert.Equal(2, plan.KeptIngredients.Count);
    }

    [Fact]
    public async Task When_the_old_database_has_deleted_rows_Then_they_arrive_with_the_hidden_items_and_undone_batches()
    {
        var (oil, gone) = (EssentialOil(Unique("Лаванда")), EssentialOil(Unique("Зникла олія")));
        var (recipe, deletedRecipe) = (Recipe(Unique("Мило"), Item(oil.Id, 12), Item(gone.Id, 4)), Recipe(Unique("Видалене"), Item(oil.Id, 1)));
        var (made, undone) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        foreach (var i in new[] { oil, gone }) await SaveAsync(_case.Old, i);
        foreach (var r in new[] { recipe, deletedRecipe }) await SaveAsync(_case.Old, r);
        await BatchAsync(_case.Old, recipe.Id, made, 12);
        await BatchAsync(_case.Old, recipe.Id, undone, 6);
        await WriteAsync(_case.Old, async db =>
        {
            await new Services.RecipeService(db).UndoBatchAsync(recipe.Id, undone, default);
            await new Services.RecipeService(db).DeleteAsync(deletedRecipe.Id, default);
            await new Services.IngredientService(db).DeleteAsync(gone.Id, default);
        });

        await _case.MergeAsync();

        Assert.True((await IngredientAsync(_case.Merged, gone.Id)).IsDeleted);
        Assert.True((await RecipeAsync(_case.Merged, deletedRecipe.Id)).IsDeleted);
        var merged = await RecipeAsync(_case.Merged, recipe.Id);
        Assert.Equal([12m, 4m], merged.Items.OrderBy(i => i.Position).Select(i => i.Amount)); // the hidden item too
        Assert.Equal([(made, false), (undone, true)], merged.Batches.OrderBy(b => b.IsDeleted).Select(b => (b.Id, b.IsDeleted)));
        // The app restores the ingredient with its place in the recipe.
        await WriteAsync(_case.Merged, async db => Assert.NotNull(await new Services.IngredientService(db).RestoreAsync(gone.Id, default)));
        Assert.Equal(2, (await ReadAsync(_case.Merged, db => new Services.RecipeService(db).GetAsync(recipe.Id, default)))!.Items.Count);
    }

    [Fact]
    public async Task When_a_recipe_is_in_both_Then_the_current_one_stays_and_gets_its_missing_batches()
    {
        var oil = EssentialOil(Unique("Лаванда"));
        var recipe = Recipe(Unique("Мило"), Item(oil.Id, 12));
        var (before, since) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        foreach (var path in new[] { _case.Old, _case.Current }) await SaveAsync(path, oil);
        await SaveAsync(_case.Old, recipe);
        await SaveAsync(_case.Current, recipe with { Name = "Нова назва", Items = [Item(oil.Id, 15)] }); // from a device that still showed it
        await BatchAsync(_case.Old, recipe.Id, before, 12);
        await BatchAsync(_case.Current, recipe.Id, since, 6);

        var plan = await _case.MergeAsync();

        var (merged, current) = (await RecipeAsync(_case.Merged, recipe.Id), await RecipeAsync(_case.Current, recipe.Id));
        Assert.Equal(("Нова назва", current.Version, 15m), (merged.Name, merged.Version, Assert.Single(merged.Items).Amount));
        Assert.Equal(new[] { before, since }.Order(), merged.Batches.Select(b => b.Id).Order());
        Assert.Contains($"the old one: «{recipe.Name}»", Report.Full(plan));
        Assert.Contains($"{oil.Name}: 12 Drop", Report.Full(plan));
    }

    [Fact]
    public async Task When_an_ingredient_that_stays_has_another_unit_Then_the_report_names_the_old_recipes_with_their_amounts()
    {
        var extract = Entry(CategoryKey.Extract);
        await EditAsync(_case.Old, extract, i => i with { Unit = MeasureUnit.Gram });
        var recipe = Recipe(Unique("Мило"), Item(extract, 2.5m));
        await SaveAsync(_case.Old, recipe);
        await EditAsync(_case.Current, extract, i => i with { InStock = true });

        var report = Report.Full(await _case.MergeAsync());

        Assert.Contains($"CHECK the recipe «{recipe.Name}»: it holds 2.5 Gram of it", report);
    }

    [Theory]
    [InlineData(false, 150)] // nobody opened the settings since the move: the old rate comes back
    [InlineData(true, 200)]
    public async Task When_the_settings_were_changed_since_the_move_Then_they_stay(bool changedSince, int rate)
    {
        await SetRateAsync(_case.Old, 150);
        if (changedSince) await SetRateAsync(_case.Current, 200);

        var plan = await _case.MergeAsync();

        Assert.Equal(rate, await ReadAsync(_case.Merged, db => db.Settings.Select(s => s.HourlyRate).SingleAsync()));
        Assert.Equal(changedSince, plan.KeptSettings is not null);
    }

    private static Task SetRateAsync(string path, decimal rate) => WriteAsync(path, async db =>
    {
        var settings = new Services.SettingsService(db);
        await settings.SaveAsync(await settings.GetAsync(default) with { HourlyRate = rate }, default);
    });

    [Fact]
    public async Task When_rows_were_only_entered_since_the_move_Then_they_stay_and_a_repeated_name_is_reported()
    {
        var name = Unique("Лаванда");
        var (old, since) = (EssentialOil(name), EssentialOil(name + " "));
        await SaveAsync(_case.Old, old);
        await SaveAsync(_case.Old, Recipe("Ранкове мило", Item(old.Id, 1)));
        await SaveAsync(_case.Current, since);
        var recipe = Recipe("ранкове мило", Item(since.Id, 2));
        await SaveAsync(_case.Current, recipe);

        var plan = await _case.MergeAsync();

        await AssertSameRowAsync(_case.Current, _case.Merged, since.Id);
        await AssertSameRowAsync(_case.Old, _case.Merged, old.Id);
        Assert.Equal(2, Assert.Single((await RecipeAsync(_case.Merged, recipe.Id)).Items).Amount);
        Assert.Equal([new("EssentialOil", name), new("Soap recipe", "Ранкове мило")], plan.SameNames);
    }

    [Fact]
    public async Task When_the_import_runs_again_Then_it_writes_nothing_whatever_happened_to_the_imported_rows()
    {
        var (entry, oil) = (Entry(CategoryKey.Mold), EssentialOil(Unique("Лаванда")));
        var recipe = Recipe(Unique("Мило"), Item(oil.Id, 12), Item(entry, 1));
        await EditAsync(_case.Old, entry, i => i with { InStock = true });
        await SaveAsync(_case.Old, oil);
        await SaveAsync(_case.Old, recipe);
        await BatchAsync(_case.Old, recipe.Id, Guid.CreateVersion7(), 6);
        await SetRateAsync(_case.Old, 150);
        Assert.False((await _case.MergeAsync()).IsEmpty);
        _case.Deploy();

        // The entry looks like the seeded one again, the recipe and the oil are changed.
        await EditAsync(_case.Current, entry, i => i with { InStock = false });
        await SetRateAsync(_case.Current, 175);
        await WriteAsync(_case.Current, async db =>
        {
            await new Services.RecipeService(db).DeleteAsync(recipe.Id, default);
            await new Services.IngredientService(db).DeleteAsync(oil.Id, default);
        });
        var before = await DumpAsync(_case.Current);

        var plan = await _case.MergeAsync();

        Assert.True(plan.IsEmpty);
        Assert.Empty(plan.KeptIngredients);
        Assert.Empty(plan.KeptRecipes);
        Assert.Equal(before, await DumpAsync(_case.Merged));
        Assert.Equal(File.ReadAllBytes(_case.Current), File.ReadAllBytes(_case.Merged)); // the script skips the upload by this
    }

    [Theory]
    [InlineData("UPDATE IngredientPacks SET IsChosen = 0", "exactly one chosen pack")]
    [InlineData("INSERT INTO RecipeItems (RecipeId, IngredientId, Amount, Position) SELECT Id, '00000000-0000-0000-0000-000000000001', '1.0', 9 FROM Recipes", "broken reference RecipeItems")]
    public async Task When_the_result_would_break_a_rule_Then_the_import_stops_and_the_current_file_is_untouched(string damage, string expected)
    {
        await SaveAsync(_case.Old, Recipe(Unique("Мило")));
        await using (var connection = await SqliteFile.OpenAsync(_case.Old, foreignKeys: false)) await connection.ExecuteAsync(damage);
        var before = File.ReadAllBytes(_case.Current);

        var error = await Assert.ThrowsAsync<ImportException>(_case.MergeAsync);

        Assert.Contains(expected, error.Message);
        Assert.Equal(before, File.ReadAllBytes(_case.Current));
        Assert.False(File.Exists(_case.Merged));
    }

    [Fact]
    public async Task When_the_copy_of_the_current_file_is_torn_Then_it_is_told_apart_so_that_it_is_downloaded_again()
    {
        var bytes = File.ReadAllBytes(_case.Current);
        Encoding.ASCII.GetBytes("torn").CopyTo(bytes, bytes.Length / 2 / 4096 * 4096);
        File.WriteAllBytes(_case.Current, bytes[..^4096]);

        var error = await Assert.ThrowsAsync<ImportException>(_case.MergeAsync);

        Assert.Equal(ImportException.DamagedCopy, error.ExitCode);
        Assert.False(File.Exists(_case.Merged));
    }

    [Fact]
    public async Task When_an_unfinished_write_lies_next_to_the_file_Then_the_import_stops()
    {
        File.WriteAllText(_case.Current + "-journal", "");

        await Assert.ThrowsAsync<ImportException>(_case.MergeAsync);
    }

    [Fact]
    public async Task When_production_has_other_migrations_than_the_checkout_Then_the_import_stops()
    {
        await using (var connection = await SqliteFile.OpenAsync(_case.Current))
            await connection.ExecuteAsync("INSERT INTO __EFMigrationsHistory VALUES ('20990101000000_Later', '10.0.16')");

        var error = await Assert.ThrowsAsync<ImportException>(_case.MergeAsync);

        Assert.Contains("other migrations", error.Message);
    }
}
