using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Data;

public static class Mapping
{
    public static SettingsDto ToDto(this AppSettings e) => new(e.HourlyRate, e.Version);

    public static IngredientDto ToDto(this Ingredient e) => new(
        e.Id, e.Category, e.Name, e.Unit, e.TypicalAmount,
        e.Packs.OrderBy(p => p.Quantity).ThenBy(p => p.Price).ThenBy(p => p.Id).Select(ToDto).ToList(),
        e.Capacity, e.UsesPerItem, e.PhotoUrl, e.InStock, e.Version, e.Color, e.ToOrder);

    public static PackDto ToDto(this IngredientPack p) => new(
        p.Id, p.Quantity, p.Price, p.IsChosen,
        p.Site is { } site && p.SourceUrl is { } url && p.RefreshedAt is { } at ? new PackSourceDto(site, url, at, p.IsGone) : null);

    public static void Apply(this Ingredient e, IngredientDto d)
    {
        e.Category = d.Category;
        e.Name = d.Name.Trim();
        e.Unit = d.Unit;
        e.TypicalAmount = d.TypicalAmount;
        e.Capacity = d.Capacity;
        e.UsesPerItem = d.UsesPerItem;
        e.PhotoUrl = d.PhotoUrl;
        e.InStock = d.InStock;
        e.ToOrder = d.ToOrder && !d.InStock;
        // Stored upper case; the validator has already checked it (null for categories without a colour).
        e.Color = d.Color?.ToUpperInvariant();
        ApplyPacks(e, d.Packs);
    }

    /// <summary>
    /// Replaces the pack set with the document's, the way recipe items are replaced (a removed pack is not remembered).
    /// The source is owned by the server: a stored site pack keeps it while its quantity and price are unchanged and
    /// loses it when either is edited (the pack is the owner's own then); a stored own pack or a new one takes the incoming
    /// source only if it is valid, so «Повернути» after a save can re-attach it. Needs <see cref="Ingredient.Packs"/> loaded.
    /// </summary>
    private static void ApplyPacks(Ingredient e, IReadOnlyList<PackDto> packs)
    {
        var wanted = packs.ToDictionary(p => p.Id);
        e.Packs.RemoveAll(p => !wanted.ContainsKey(p.Id));
        foreach (var d in packs)
        {
            var pack = e.Packs.FirstOrDefault(p => p.Id == d.Id);
            if (pack is null)
            {
                pack = new IngredientPack { Id = d.Id, IngredientId = e.Id };
                e.Packs.Add(pack);
            }
            if (pack.Site is null)
            {
                // Own or new: adopts the incoming source if it is valid.
                if (d.Source is { } source && PackSource.IsValid(source))
                {
                    pack.Site = source.Site;
                    pack.SourceUrl = source.Url;
                    pack.RefreshedAt = source.RefreshedAt;
                    pack.IsGone = source.Gone;
                }
            }
            else if (pack.Quantity != d.Quantity || pack.Price != d.Price)
            {
                // Edited by hand: the pack is the owner's own from now on.
                pack.Site = pack.SourceUrl = null;
                pack.RefreshedAt = null;
                pack.IsGone = false;
            }
            pack.Quantity = d.Quantity;
            pack.Price = d.Price;
            pack.IsChosen = d.Chosen;
        }
    }

    /// <summary>Needs <see cref="Recipe.Items"/> and <see cref="Recipe.Batches"/> loaded.</summary>
    public static RecipeDto ToDto(this Recipe e)
    {
        // Deleted batches are skipped here too, in case a caller loaded them with IgnoreQueryFilters.
        // Picked in memory because SQLite cannot order by DateTimeOffset.
        var last = e.Batches.Where(b => !b.IsDeleted).MaxBy(b => b.CreatedAt);
        return new(
            e.Id, e.Line, e.Name, e.Description, e.Weight, e.TimeMinutes, e.BatchSize, e.PhotoUrl,
            e.Items.OrderBy(i => i.Position).Select(i => new RecipeItemDto(i.IngredientId, i.Amount)).ToList(),
            e.Version, e.UpdatedAt, e.CreatedAt,
            IsDraft: e.IsDraft && last is null,
            LastBatch: last is null ? null : new RecipeBatchDto(last.Id, last.CreatedAt, last.Pieces));
    }

    /// <summary>
    /// Copies the fields the user edits and replaces the composition with the document's items.
    /// Server-owned fields (draft flag, batches, timestamps) are never taken from the document.
    /// </summary>
    public static void Apply(this Recipe e, RecipeDto d)
    {
        e.Name = d.Name.Trim();
        e.Description = d.Description;
        e.Weight = Categories.Line(e.Line).WeightOf(d.Weight);
        e.TimeMinutes = d.TimeMinutes;
        e.BatchSize = d.BatchSize;
        e.PhotoUrl = d.PhotoUrl;

        var wanted = d.Items.Select((item, position) => (item, position)).ToDictionary(x => x.item.IngredientId);
        e.Items.RemoveAll(i => !wanted.ContainsKey(i.IngredientId));
        foreach (var (item, position) in wanted.Values)
        {
            var existing = e.Items.FirstOrDefault(i => i.IngredientId == item.IngredientId);
            if (existing is null)
                e.Items.Add(new RecipeItem { RecipeId = e.Id, IngredientId = item.IngredientId, Amount = item.Amount, Position = position });
            else
            {
                existing.Amount = item.Amount;
                existing.Position = position;
            }
        }
    }
}
