using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Tests;

/// <summary>The supplier catalog seeded as ingredients (<c>tools/aromasoap/scrape.py</c> builds it).</summary>
public class CatalogSeedTests
{
    [Fact]
    public void When_the_catalog_is_validated_Then_every_entry_is_a_valid_ingredient()
    {
        Assert.NotEmpty(CatalogSeed.Entries);
        Assert.All(CatalogSeed.Entries, e =>
        {
            var dto = new IngredientDto(e.Id, e.Line, e.Category, e.Name, e.Unit, e.TypicalAmount, e.PurchaseQuantity,
                e.PurchasePrice, e.Capacity, e.UsesPerItem, e.PhotoUrl, Color: e.Color);
            Assert.True(IngredientValidator.Validate(dto).IsValid, e.Name);
        });
        Assert.Equal(CatalogSeed.Entries.Count, CatalogSeed.Entries.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void When_the_catalog_is_loaded_Then_every_scraped_category_is_covered()
    {
        var categories = CatalogSeed.Entries.Select(e => e.Category).ToHashSet();

        Assert.Superset(categories, new HashSet<CategoryKey>
        {
            CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Fragrance, CategoryKey.Extract,
        });
    }

    [Fact]
    public async Task When_the_catalog_is_seeded_again_Then_entries_are_added_once_out_of_stock_and_user_deletions_stay()
    {
        await using var factory = new ApiFactory { SeedCatalog = true };
        var http = factory.CreateClient();
        var soap = await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");
        Assert.Equal(CatalogSeed.Entries.Count, soap!.Count);
        Assert.All(soap, i => Assert.False(i.InStock, i.Name));

        var deleted = soap[0];
        (await http.DeleteAsync($"/api/ingredients/{deleted.Id}")).EnsureSuccessStatusCode();
        var added = await factory.WithDbAsync(db => CatalogSeed.SeedAsync(db));

        Assert.Equal(0, added);
        Assert.False(await factory.WithDbAsync(db => db.Ingredients.AnyAsync(i => i.Id == deleted.Id)));
    }

    [Fact]
    public void When_catalog_colours_are_checked_Then_they_are_palette_colours_on_colour_categories_only()
    {
        var palette = Palette.Colors.Select(c => c.Hex).ToHashSet();
        var colored = CatalogSeed.Entries.Where(e => e.Color is not null).ToList();

        Assert.NotEmpty(colored);
        Assert.All(colored, e =>
        {
            Assert.True(Palette.IsValid(e.Color), e.Name);
            Assert.Contains(e.Color!, palette);
            Assert.True(Palette.UsesColor(Categories.Get(e.Line, e.Category).Art), $"{e.Category}: {e.Name}");
        });
        Assert.Contains(colored, e => e.Category == CategoryKey.Pigment);
        Assert.Contains(colored, e => e.Category == CategoryKey.SoapBase);
    }

    [Fact]
    public async Task When_the_catalog_is_seeded_Then_new_entries_get_their_colour_and_reseeding_never_refills_it()
    {
        await using var factory = new ApiFactory { SeedCatalog = true };
        var violet = CatalogSeed.Get(CategoryKey.Pigment, "Рідкий барвник фіолетовий");
        Assert.Equal("#8E6AD8", violet.Color);
        var http = factory.CreateClient();
        async Task<IngredientDto> Get() =>
            (await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == violet.Id);
        Assert.Equal(violet.Color, (await Get()).Color);

        // The user chose «Без кольору»: neither the next start's seeding nor the API puts the catalog colour back.
        (await http.PutAsJsonAsync($"/api/ingredients/{violet.Id}", (await Get()) with { Color = null })).EnsureSuccessStatusCode();
        await factory.WithDbAsync(db => CatalogSeed.SeedAsync(db));

        Assert.Null((await Get()).Color);
    }

    [Fact]
    public async Task When_colours_are_filled_Then_only_catalog_rows_without_a_colour_get_the_catalog_colour()
    {
        await using var factory = new ApiFactory { SeedCatalog = true };
        var http = factory.CreateClient();
        var violet = CatalogSeed.Get(CategoryKey.Pigment, "Рідкий барвник фіолетовий");
        var red = CatalogSeed.Get(CategoryKey.Pigment, "Рідкий барвник червоний");
        var own = await http.SaveAsync(TestCatalog.Pigment(TestCatalog.Unique("Власний")));
        await factory.WithDbAsync(async db =>
        {
            foreach (var row in db.Ingredients.Where(i => i.Color != null)) row.Color = null;
            db.Ingredients.First(i => i.Id == red.Id).Color = "#112233";
            db.Ingredients.First(i => i.Id == own.Id).Color = null;
            return await db.SaveChangesAsync();
        });

        var filled = await factory.WithDbAsync(db => CatalogSeed.FillColorsAsync(db));

        Assert.Equal(CatalogSeed.Entries.Count(e => e.Color is not null) - 1, filled);
        var rows = await factory.WithDbAsync(db => db.Ingredients.Where(i => i.Id == violet.Id || i.Id == red.Id || i.Id == own.Id).ToListAsync());
        Assert.Equal(violet.Color, rows.Single(r => r.Id == violet.Id).Color);
        Assert.Equal("#112233", rows.Single(r => r.Id == red.Id).Color);
        Assert.Null(rows.Single(r => r.Id == own.Id).Color);
        Assert.Equal(0, await factory.WithDbAsync(db => CatalogSeed.FillColorsAsync(db)));
    }
}
