using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Text;

namespace SoapAndSoul.Domain.Shopping;

public sealed record ShoppingItem(IngredientDto Ingredient);

/// <summary>
/// What to buy: ingredients that are not in stock but are used by recipes, of every line. Derived from the stock flag and
/// the draft status, so it has nothing of its own to store.
/// </summary>
/// <param name="ForRecipes">Used by at least one recipe that is not a draft.</param>
public sealed record ShoppingList(IReadOnlyList<ShoppingItem> ForRecipes)
{
    /// <summary>The number on the «Комора» button: only what made recipes need.</summary>
    public int Count => ForRecipes.Count;

    /// <summary>Sorted by the first line (in display order) of the recipes that use it, then category order in that line, then name; a shared ingredient is one row.</summary>
    public static ShoppingList Build(IEnumerable<IngredientDto> ingredients, IReadOnlyCollection<RecipeDto> recipes)
    {
        // Most out-of-stock ingredients are supplier-catalog entries no recipe uses, so start from the recipes.
        var usedBy = recipes
            .SelectMany(r => r.Items.Select(i => (i.IngredientId, Recipe: r)))
            .ToLookup(x => x.IngredientId, x => x.Recipe);
        var items = ingredients
            .Where(i => !i.InStock && usedBy.Contains(i.Id))
            .Select(i => (Ingredient: i, Recipes: usedBy[i.Id].ToList()))
            .Select(x => (x.Ingredient, x.Recipes, Line: x.Recipes.Select(r => LineOrder(r.Line)).Min()))
            .OrderBy(x => x.Line)
            .ThenBy(x => CategoryOrder(x.Ingredient, x.Line))
            .ThenBy(x => x.Ingredient.Name, UkrainianComparer.Instance)
            .Where(x => x.Recipes.Any(r => !r.IsDraft)) // what only drafts use is not to buy yet
            .Select(x => new ShoppingItem(x.Ingredient))
            .ToList();
        return new(items);
    }

    /// <summary>The recipe's ingredients that are not in stock («Немає: …»), in recipe order.</summary>
    public static IReadOnlyList<IngredientDto> OutOfStock(RecipeDto recipe, Func<Guid, IngredientDto?> lookup) =>
        [.. recipe.Items.Select(i => lookup(i.IngredientId)).OfType<IngredientDto>().Where(i => !i.InStock)];

    private static int LineOrder(CosmeticLine line) =>
        Categories.Lines.Select(l => l.Line).ToList().IndexOf(line);

    private static int CategoryOrder(IngredientDto i, int lineOrder) =>
        Categories.For(Categories.Lines[lineOrder].Line).Select(c => c.Key).ToList().IndexOf(i.Category);
}
