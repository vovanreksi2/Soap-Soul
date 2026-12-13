using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Text;

namespace SoapAndSoul.Domain.Shopping;

/// <summary>Where an ingredient stands in the «Спершу немає» order of the pantry.</summary>
public enum PantryRank
{
    /// <summary>Not in stock and a recipe that has been made needs it.</summary>
    NeededByRecipes = 0,

    /// <summary>Not in stock and only drafts need it.</summary>
    NeededByDrafts = 1,

    /// <summary>In stock, or not in stock and used by nothing.</summary>
    Rest = 2,
}

/// <param name="Recipes">Recipes (of every line) that use the ingredient, drafts included.</param>
/// <param name="MadeRecipes">Of them, the recipes that are not drafts.</param>
public sealed record PantryEntry(IngredientDto Ingredient, int Recipes, int MadeRecipes)
{
    public bool InStock => Ingredient.InStock;

    /// <summary>The pantry holds what is in stock and what any recipe uses; everything else is the reference («Довідник»).</summary>
    public bool InPantry => InStock || Recipes > 0;

    public PantryRank Rank => InStock ? PantryRank.Rest
        : MadeRecipes > 0 ? PantryRank.NeededByRecipes
        : Recipes > 0 ? PantryRank.NeededByDrafts
        : PantryRank.Rest;
}

/// <summary>
/// «Комора»: one pantry for every line. It holds the ingredients that are in stock or used by any recipe; the rest of the
/// reference shows only as search results. Derived from the stock flag and the recipes, so nothing of its own is stored.
/// </summary>
public sealed class Pantry
{
    private readonly ILookup<Guid, RecipeDto> _usedBy;

    /// <param name="recipes">The recipes of every line.</param>
    public Pantry(IEnumerable<RecipeDto> recipes) => _usedBy = ShoppingList.UsedBy(recipes);

    public PantryEntry Entry(IngredientDto ingredient)
    {
        var recipes = _usedBy[ingredient.Id].DistinctBy(r => r.Id).ToList();
        return new(ingredient, recipes.Count, recipes.Count(r => !r.IsDraft));
    }

    /// <summary>The entries of the ingredients the pantry holds, ordered by <see cref="Order"/>.</summary>
    public IReadOnlyList<PantryEntry> Members(IEnumerable<IngredientDto> ingredients, bool byNeed) =>
        Order(ingredients.Select(Entry).Where(e => e.InPantry), byNeed);

    /// <summary>The entries of the ingredients outside the pantry, by name.</summary>
    public IReadOnlyList<PantryEntry> Others(IEnumerable<IngredientDto> ingredients) =>
        Order(ingredients.Select(Entry).Where(e => !e.InPantry), byNeed: false);

    /// <summary>«Спершу немає» (what recipes need, then what drafts need, then the rest; by name inside each) or «За назвою».</summary>
    public static IReadOnlyList<PantryEntry> Order(IEnumerable<PantryEntry> entries, bool byNeed) =>
    [
        .. entries.OrderBy(e => byNeed ? (int)e.Rank : 0)
            .ThenBy(e => e.Ingredient.Name, UkrainianComparer.Instance),
    ];
}
