using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Tests;

/// <summary>The supplier catalog seeded as ingredients (a frozen file).</summary>
public class CatalogSeedTests
{
    [Fact]
    public void When_the_catalog_is_validated_Then_every_entry_is_a_valid_ingredient()
    {
        Assert.NotEmpty(CatalogSeed.Entries);
        Assert.All(CatalogSeed.Entries, e =>
        {
            var dto = new IngredientDto(e.Id, e.Category, e.Name, e.Unit, e.TypicalAmount,
                [new PackDto(e.Id, e.PurchaseQuantity, e.PurchasePrice, true, new PackSourceDto(CatalogSeed.Site, e.Source, CatalogSeed.ScrapedAt))], e.Capacity, e.UsesPerItem, e.PhotoUrl, Color: e.Color);
            Assert.True(IngredientValidator.Validate(dto).IsValid, e.Name);
        });
        Assert.Equal(CatalogSeed.Entries.Count, CatalogSeed.Entries.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public async Task When_the_catalog_is_seeded_Then_CO2_extracts_are_in_millilitres()
    {
        // aromasoap.json is frozen with the CO2 extracts in drops (3 крап, a 5 г pack); the seed converts them on load.
        var co2 = CatalogSeed.Entries.Where(e => e.Category == CategoryKey.Extract && e.Name.Contains("CO2", StringComparison.Ordinal)).ToList();
        Assert.Equal(7, co2.Count);
        Assert.All(co2, e => Assert.Equal((MeasureUnit.Milliliter, 0.15m, 5m), (e.Unit, e.TypicalAmount, e.PurchaseQuantity)));
        Assert.All(CatalogSeed.Entries, e => Assert.Contains(e.Unit, Categories.Definition(e.Category)!.Units));
        Assert.Equal(CatalogSeed.IdFor(co2[0].Source), co2[0].Id); // the id still derives from the product url

        await using var factory = new ApiFactory { SeedCatalog = true };
        var stored = await factory.WithDbAsync(db => db.Ingredients.Where(i => i.Category == CategoryKey.Extract).ToListAsync());
        Assert.All(co2, e =>
        {
            var row = stored.Single(i => i.Id == e.Id);
            Assert.Equal((MeasureUnit.Milliliter, 0.15m), (row.Unit, row.TypicalAmount));
            Assert.Equal((5m, CatalogSeed.Site, e.Source), (row.Packs.Single().Quantity, row.Packs.Single().Site, row.Packs.Single().SourceUrl));
        });
        Assert.DoesNotContain(stored, i => i.Unit == MeasureUnit.Drop);
    }

    [Fact]
    public void When_a_catalog_entry_is_in_a_unit_its_category_allows_Then_it_is_kept_as_it_is_and_otherwise_converted()
    {
        var pigment = new CatalogSeed.Entry(CategoryKey.Pigment, "Барвник", MeasureUnit.Drop, 3, 10, 90, null, 1, null, "https://www.aromasoap.com.ua/ua/a.html");
        var extract = pigment with { Category = CategoryKey.Extract, Name = "CO2 екстракт" };
        var dye = pigment with { Category = CategoryKey.Dye, Name = "Барвник для свічок" };

        Assert.Same(pigment, CatalogSeed.InAllowedUnit(pigment));
        Assert.Equal(extract with { Unit = MeasureUnit.Milliliter, TypicalAmount = 0.15m }, CatalogSeed.InAllowedUnit(extract));
        // No conversion reaches grams from drops: a candle dye in drops is not a catalog entry the seed can store.
        Assert.Throws<InvalidOperationException>(() => CatalogSeed.InAllowedUnit(dye));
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
            Assert.True(Palette.UsesColor(Categories.Definition(e.Category)!.Art), $"{e.Category}: {e.Name}");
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
    public async Task When_a_database_from_before_the_colour_migration_is_migrated_Then_catalog_rows_get_their_colour_once()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite(connection).Options;
        await using var db = new SoapAndSoulDbContext(options);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var colorMigration = migrations.Single(m => m.EndsWith("_IngredientColor", StringComparison.Ordinal));
        await migrator.MigrateAsync(migrations[migrations.IndexOf(colorMigration) - 1]);

        // Rows as the old seed (and a user) left them: no Color column yet.
        var violet = CatalogSeed.Get(CategoryKey.Pigment, "Рідкий барвник фіолетовий");
        var plainMold = CatalogSeed.Entries.First(e => e.Category == CategoryKey.Mold);
        var own = Guid.CreateVersion7();
        foreach (var (id, category, name) in new[] { (violet.Id, "Pigment", "каталог"), (plainMold.Id, "Mold", "форма"), (own, "Pigment", "власний") })
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Ingredients (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Line, Category, Name, Unit, TypicalAmount,
                    PurchaseQuantity, PurchasePrice, UsesPerItem, InStock)
                VALUES ({id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {Guid.NewGuid()}, 0, 'Soap', {category}, {name}, 'Drop', '3',
                    '10', '100', 1, 0)
                """);

        await db.Database.MigrateAsync();

        var colors = await db.Ingredients.ToDictionaryAsync(i => i.Id, i => i.Color);
        Assert.Equal(violet.Color, colors[violet.Id]);
        Assert.Null(colors[plainMold.Id]);
        Assert.Null(colors[own]);

        // Seeding afterwards never refills a colour the user cleared.
        (await db.Ingredients.SingleAsync(i => i.Id == violet.Id)).Color = null;
        await db.SaveChangesAsync();
        await CatalogSeed.SeedAsync(db);
        await CatalogSeed.SeedAsync(db);

        Assert.Null((await db.Ingredients.AsNoTracking().SingleAsync(i => i.Id == violet.Id)).Color);
    }

    [Fact]
    public void When_catalog_urls_are_checked_Then_every_source_is_a_valid_pack_source()
    {
        Assert.All(CatalogSeed.Entries, e =>
            Assert.True(PackSource.IsValid(new PackSourceDto(CatalogSeed.Site, e.Source, CatalogSeed.ScrapedAt)), e.Source));
    }

    [Fact]
    public async Task When_the_catalog_is_seeded_Then_every_entry_gets_one_chosen_pack_with_its_source()
    {
        await using var factory = new ApiFactory { SeedCatalog = true };
        var http = factory.CreateClient();

        var soap = await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");

        Assert.All(soap!, i =>
        {
            var pack = Assert.Single(i.Packs);
            Assert.True(pack.Chosen);
            Assert.Equal(i.Id, pack.Id);
            Assert.Equal(CatalogSeed.Site, pack.Source!.Site);
            Assert.Equal(CatalogSeed.ScrapedAt, pack.Source.RefreshedAt);
            Assert.False(pack.Source.Gone);
        });
        var violet = CatalogSeed.Get(CategoryKey.Pigment, "Рідкий барвник фіолетовий");
        var seeded = soap!.Single(i => i.Id == violet.Id).ChosenPack()!;
        Assert.Equal((violet.PurchaseQuantity, violet.PurchasePrice, violet.Source), (seeded.Quantity, seeded.Price, seeded.Source!.Url));
    }

    [Fact]
    public async Task When_a_database_from_before_the_packs_is_migrated_Then_every_purchase_becomes_a_chosen_pack_and_the_catalog_ones_get_their_source()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SoapAndSoulDbContext>().UseSqlite(connection).Options;
        await using var db = new SoapAndSoulDbContext(options);
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var packsMigration = migrations.Single(m => m.EndsWith("_IngredientPacks", StringComparison.Ordinal));
        await migrator.MigrateAsync(migrations[migrations.IndexOf(packsMigration) - 1]);

        // Rows as the old app left them: one purchase per ingredient. The catalog's prices are written with another scale
        // («39» for 39.0), as a form save does, and must still match.
        var entries = CatalogSeed.Entries.Where(e => e.Category == CategoryKey.Mold).Take(3).ToList();
        var untouched = entries[0];
        var repriced = entries[1];
        var requantified = entries[2];
        var own = Guid.CreateVersion7();
        var deletedOwn = Guid.CreateVersion7();
        static string Text(decimal value) => value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
        var rows = new[]
        {
            (untouched.Id, Text(untouched.PurchaseQuantity), Text(untouched.PurchasePrice), 0),
            (repriced.Id, Text(repriced.PurchaseQuantity), Text(repriced.PurchasePrice + 5), 0),
            (requantified.Id, Text(requantified.PurchaseQuantity + 1), Text(requantified.PurchasePrice), 0),
            (own, "1", "180", 0),
            (deletedOwn, "2", "70", 1),
        };
        foreach (var (id, quantity, price, deleted) in rows)
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO Ingredients (Id, CreatedAt, UpdatedAt, Version, IsDeleted, Line, Category, Name, Unit, TypicalAmount,
                    PurchaseQuantity, PurchasePrice, UsesPerItem, InStock)
                VALUES ({id}, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', {Guid.NewGuid()}, {deleted}, 'Soap', 'Mold', {"форма " + id}, 'Piece', '1',
                    {quantity}, {price}, 1, 0)
                """);

        await db.Database.MigrateAsync();

        var packs = await db.IngredientPacks.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(rows.Length, packs.Count);
        Assert.All(packs, p =>
        {
            Assert.Equal(p.IngredientId, p.Id);
            Assert.True(p.IsChosen);
            Assert.False(p.IsGone);
        });
        var fromCatalog = packs.Single(p => p.Id == untouched.Id);
        Assert.Equal((untouched.PurchaseQuantity, untouched.PurchasePrice), (fromCatalog.Quantity, fromCatalog.Price));
        Assert.Equal((CatalogSeed.Site, untouched.Source, CatalogSeed.ScrapedAt), (fromCatalog.Site, fromCatalog.SourceUrl, fromCatalog.RefreshedAt));
        // Edited by the owner, or never from the catalog: their own packs.
        Assert.All(new[] { repriced.Id, requantified.Id, own, deletedOwn }, id =>
        {
            var pack = packs.Single(p => p.Id == id);
            Assert.Null(pack.Site);
            Assert.Null(pack.SourceUrl);
            Assert.Null(pack.RefreshedAt);
        });
        Assert.Equal((repriced.PurchasePrice + 5), packs.Single(p => p.Id == repriced.Id).Price);
        Assert.Equal((2m, 70m), (packs.Single(p => p.Id == deletedOwn).Quantity, packs.Single(p => p.Id == deletedOwn).Price));

        // The packs come back through the model: the DTO of a migrated ingredient has its chosen pack and source.
        var dto = (await db.Ingredients.AsNoTracking().SingleAsync(i => i.Id == untouched.Id)).ToDto();
        Assert.Equal(untouched.Source, dto.ChosenPack()!.Source!.Url);
        Assert.DoesNotContain(nameof(IngredientDto.Packs), IngredientValidator.Validate(dto).Keys);
    }
}
