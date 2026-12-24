using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Import;

/// <summary>Rows with the same id in both databases where the current one stays.</summary>
internal sealed record Kept<T>(T Old, T Current);

/// <summary>Two rows of the same kind and name with different ids; both stay.</summary>
internal sealed record SameName(string Kind, string Name);

/// <summary>
/// What the merge takes from the old database. What a person entered into the current one always stays: a row only in the
/// current database is not looked at, and one in both is replaced only when it is a catalog entry nobody touched.
/// A row imported by an earlier run is left alone whatever happened to it since, so running the import again is safe.
/// </summary>
internal sealed class MergePlan
{
    public Contents Old { get; }
    public Contents Current { get; }

    /// <summary>Old ingredients that are not in the current database.</summary>
    public HashSet<Guid> AddedIngredients { get; } = [];
    /// <summary>Untouched catalog entries that take the old row and its packs.</summary>
    public HashSet<Guid> ReplacedIngredients { get; } = [];
    public HashSet<Guid> AddedRecipes { get; } = [];
    public HashSet<Guid> AddedBatches { get; } = [];
    public bool TakesSettings { get; }

    public List<Kept<Ingredient>> KeptIngredients { get; } = [];
    public List<Kept<Recipe>> KeptRecipes { get; } = [];
    public Kept<AppSettings>? KeptSettings { get; }
    public List<SameName> SameNames { get; } = [];

    public IEnumerable<Guid> TakenIngredients => AddedIngredients.Concat(ReplacedIngredients);
    public bool IsEmpty => AddedIngredients.Count + ReplacedIngredients.Count + AddedRecipes.Count + AddedBatches.Count == 0 && !TakesSettings;

    public MergePlan(Contents old, Contents current)
    {
        (Old, Current) = (old, current);

        var used = UsedIngredients(old, current);
        foreach (var (id, was) in old.Ingredients)
        {
            if (!current.Ingredients.TryGetValue(id, out var now)) AddedIngredients.Add(id);
            else if (IsImported(was, now)) continue;
            // An untouched entry can already be in a recipe entered since: a deleted row would hide it there and another
            // unit would change what its amount means.
            else if (IsUntouched(now) && !(used.Contains(id) && (was.IsDeleted || was.Unit != now.Unit))) ReplacedIngredients.Add(id);
            else KeptIngredients.Add(new(was, now));
        }

        foreach (var (id, was) in old.Recipes)
        {
            if (!current.Recipes.TryGetValue(id, out var now)) AddedRecipes.Add(id);
            else if (!IsImported(was, now)) KeptRecipes.Add(new(was, now));
        }
        // By their own ids: a batch can be missing from a recipe that is in both, and one with only a count never changed the recipe.
        AddedBatches.UnionWith(old.Batches.Select(b => b.Id).Except(current.Batches.Select(b => b.Id)));

        if (old.Settings.Version != current.Settings.Version && old.Settings.Version != AppSettings.InitialVersion)
        {
            if (current.Settings.Version == AppSettings.InitialVersion) TakesSettings = true;
            else KeptSettings = new(old.Settings, current.Settings);
        }

        FindSameNames(old.Ingredients, current.Ingredients, i => i.Category.ToString(), i => i.Name);
        FindSameNames(old.Recipes, current.Recipes, r => $"{r.Line} recipe", r => r.Name);
    }

    /// <summary>
    /// A row is created once, so the same creation time in both means that it came from the old database. Other dates and
    /// versions say nothing: migrations and price refreshes write them too.
    /// </summary>
    private static bool IsImported(TrackedEntity old, TrackedEntity current) => old.CreatedAt == current.CreatedAt;

    /// <summary>The ingredients of the recipes entered into the current database.</summary>
    private static HashSet<Guid> UsedIngredients(Contents old, Contents current) =>
        [.. current.Recipes.Values.Where(r => !(old.Recipes.TryGetValue(r.Id, out var was) && IsImported(was, r))).SelectMany(r => r.Items).Select(i => i.IngredientId)];

    private static readonly Dictionary<Guid, CatalogSeed.Entry> Catalog = CatalogSeed.Entries.ToDictionary(e => e.Id);

    /// <summary>
    /// A supplier entry as the seeding or a price refresh wrote it. Judged by its content: a refresh changes the dates and
    /// prices of an entry nobody touched, and a device with an old copy can create a row that looks brand new. A price typed
    /// by hand drops the pack's site; a chosen size of one's own is not the pack with the entry's id.
    /// </summary>
    public static bool IsUntouched(Ingredient i)
    {
        if (i.IsDeleted || i.InStock || i.ToOrder) return false;
        if (i.Packs.Any(p => p.Site is null) || !i.Packs.Where(p => p.IsChosen).Select(p => p.Id).SequenceEqual([i.Id])) return false;
        if (Catalog.TryGetValue(i.Id, out var seed))
            return (i.Category, i.Name, i.Unit, i.TypicalAmount) == (seed.Category, seed.Name, seed.Unit, seed.TypicalAmount)
                && (i.Capacity, i.UsesPerItem, i.PhotoUrl, i.Color) == (seed.Capacity, seed.UsesPerItem, seed.PhotoUrl, seed.Color);
        // A product a refresh added: there is nothing to compare it with, so it must not have been saved since. A row that a
        // device with an old copy created carries packs read long before it.
        return i.UpdatedAt == i.CreatedAt && i.Packs.All(p => p.RefreshedAt > i.CreatedAt.AddDays(-1));
    }

    private void FindSameNames<T>(IReadOnlyDictionary<Guid, T> old, IReadOnlyDictionary<Guid, T> current, Func<T, string> kind, Func<T, string> name)
        where T : TrackedEntity
    {
        (string, string) Key(T row) => (kind(row), name(row).Trim().ToLowerInvariant());
        var entered = current.Values.Where(r => !r.IsDeleted && !old.ContainsKey(r.Id)).ToLookup(Key);
        SameNames.AddRange(old.Values.Where(r => !r.IsDeleted && entered.Contains(Key(r))).Select(r => new SameName(kind(r), name(r))));
    }
}
