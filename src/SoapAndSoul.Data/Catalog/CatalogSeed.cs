using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Data.Catalog;

/// <summary>
/// Supplier catalog (<c>aromasoap.json</c>, read once from the site and frozen: later reads are <c>Api/Sites</c>) seeded as ingredients.
/// Ids are derived from the product URL, so seeding is idempotent and never brings back
/// an entry the user has edited, renamed or deleted; new catalog entries are added on the next start.
/// Each entry gets one chosen pack with its source (the product page).
/// Entries start out of stock: the catalog is a reference the user picks what they own from.
/// </summary>
public static class CatalogSeed
{
    public sealed record Entry(
        CategoryKey Category, string Name, MeasureUnit Unit, decimal TypicalAmount,
        decimal PurchaseQuantity, decimal PurchasePrice, decimal? Capacity, int UsesPerItem, string? PhotoUrl, string Source, string? Color = null)
    {
        public Guid Id { get; } = IdFor(Source);
    }

    /// <summary>The supplier of every entry and when its prices in <c>aromasoap.json</c> were read.</summary>
    public const string Site = "aromasoap.com.ua";
    public static readonly DateTimeOffset ScrapedAt = new(2026, 9, 29, 0, 0, 0, TimeSpan.Zero);

    private static readonly Lazy<IReadOnlyList<Entry>> Catalog = new(Load);

    public static IReadOnlyList<Entry> Entries => Catalog.Value;

    /// <summary>Adds catalog entries that were never stored; returns how many were added.</summary>
    public static async Task<int> SeedAsync(SoapAndSoulDbContext db, CancellationToken ct = default)
    {
        // Every stored id (deleted ones too), compared in memory: an IN list of the whole catalog would exceed
        // SQL Server's 2100-parameter limit.
        var existing = await db.Ingredients.IgnoreQueryFilters().Select(i => i.Id).ToListAsync(ct);
        var missing = Entries.ExceptBy(existing, e => e.Id).ToList();
        if (missing.Count == 0) return 0;

        var now = DateTimeOffset.UtcNow;
        db.Ingredients.AddRange(missing.Select(e => new Ingredient
        {
            Id = e.Id, Category = e.Category, Name = e.Name, Unit = e.Unit, TypicalAmount = e.TypicalAmount,
            Capacity = e.Capacity, UsesPerItem = e.UsesPerItem, PhotoUrl = e.PhotoUrl, InStock = false, Color = e.Color,
            CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid(),
            // The pack's id is the entry's: unique, and the same one the migration gave the packs of existing rows.
            Packs =
            [
                new IngredientPack
                {
                    Id = e.Id, IngredientId = e.Id, Quantity = e.PurchaseQuantity, Price = e.PurchasePrice, IsChosen = true,
                    Site = Site, SourceUrl = e.Source, RefreshedAt = ScrapedAt,
                },
            ],
        }));
        await db.SaveChangesAsync(ct);
        return missing.Count;
    }

    /// <summary>The catalog entry with this exact name (for sample recipes).</summary>
    public static Entry Get(CategoryKey category, string name) =>
        Entries.Single(e => e.Category == category && e.Name == name);

    private static IReadOnlyList<Entry> Load()
    {
        using var stream = typeof(CatalogSeed).Assembly.GetManifestResourceStream("SoapAndSoul.Data.Catalog.aromasoap.json")
            ?? throw new InvalidOperationException("Embedded catalog aromasoap.json is missing.");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        return [.. (JsonSerializer.Deserialize<List<Entry>>(stream, options) ?? []).Select(InAllowedUnit)];
    }

    /// <summary>
    /// The entry in a unit its category allows. The file is frozen, so an entry in a unit the category no longer allows (the
    /// CO2 extracts, kept in drops) is converted to the first allowed unit <see cref="Units.Convert"/> reaches (3 крап → 0,15 мл);
    /// the pack's quantity is in the purchase unit, which converts the same way (ml stays ml). The migration that narrowed the
    /// units converted the rows already stored. Unlike that migration (candle dye in drops → г, 1 мл ≈ 1 г), this throws when no
    /// conversion reaches an allowed unit: the catalog has no candle dye, so the difference never shows.
    /// </summary>
    public static Entry InAllowedUnit(Entry entry)
    {
        var units = Categories.Definition(entry.Category)?.Units ?? [];
        if (units.Contains(entry.Unit)) return entry;
        foreach (var unit in units)
        {
            if (Units.Convert(entry.TypicalAmount, entry.Unit, unit) is not { } typical
                || Units.Convert(entry.PurchaseQuantity, entry.Unit.PurchaseUnit(), unit.PurchaseUnit()) is not { } quantity) continue;
            return entry with { Unit = unit, TypicalAmount = typical, PurchaseQuantity = quantity };
        }
        throw new InvalidOperationException($"Catalog entry «{entry.Name}» is in {entry.Unit}, which {entry.Category} no longer allows.");
    }

    /// <summary>
    /// Name-based (version 5) UUID of the product URL: the id of the catalog ingredient (and of its first pack). The prefix is the
    /// same for every site, because the ids of the entries already stored depend on it.
    /// </summary>
    public static Guid IdFor(string source)
    {
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes("aromasoap:" + source));
        var bytes = hash.AsSpan(0, 16).ToArray();
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
