using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Text;

namespace SoapAndSoul.Domain.Shopping;

/// <param name="UsedIn">Names of the recipes that use the ingredient.</param>
public sealed record ShoppingItem(IngredientDto Ingredient, IReadOnlyList<string> UsedIn);

/// <summary>
/// What to buy: ingredients that are not in stock but are used by recipes, of every line. Derived from the stock flag and
/// the draft status, so it has nothing of its own to store.
/// </summary>
/// <param name="ForRecipes">Used by at least one recipe that is not a draft.</param>
/// <param name="DraftsOnly">Used only by drafts (ideas being tried, often with catalog-only ingredients).</param>
public sealed record ShoppingList(IReadOnlyList<ShoppingItem> ForRecipes, IReadOnlyList<ShoppingItem> DraftsOnly)
{
    /// <summary>The number on the «Комора» button: only what made recipes need.</summary>
    public int Count => ForRecipes.Count;

    public bool IsEmpty => ForRecipes.Count == 0 && DraftsOnly.Count == 0;

    /// <summary>Sorted by the first line (in display order) of the recipes that use it, then category order in that line, then name; a shared ingredient is one row.</summary>
    public static ShoppingList Build(IEnumerable<IngredientDto> ingredients, IReadOnlyCollection<RecipeDto> recipes)
    {
        // Most out-of-stock ingredients are supplier-catalog entries no recipe uses, so start from the recipes.
        var usedBy = UsedBy(recipes);
        var items = ingredients
            .Where(i => !i.InStock && usedBy.Contains(i.Id))
            .Select(i => (Ingredient: i, Recipes: usedBy[i.Id].ToList()))
            .Select(x => (x.Ingredient, x.Recipes, Line: x.Recipes.Select(r => LineOrder(r.Line)).Min()))
            .OrderBy(x => x.Line)
            .ThenBy(x => CategoryOrder(x.Ingredient, x.Line))
            .ThenBy(x => x.Ingredient.Name, UkrainianComparer.Instance)
            .Select(x => (Item: new ShoppingItem(x.Ingredient, [.. x.Recipes.Select(r => r.Name).Order(UkrainianComparer.Instance)]),
                ForRecipe: x.Recipes.Any(r => !r.IsDraft)))
            .ToList();
        return new([.. items.Where(x => x.ForRecipe).Select(x => x.Item)], [.. items.Where(x => !x.ForRecipe).Select(x => x.Item)]);
    }

    /// <summary>The recipes that use each ingredient.</summary>
    public static ILookup<Guid, RecipeDto> UsedBy(IEnumerable<RecipeDto> recipes) => recipes
        .SelectMany(r => r.Items.Select(i => (i.IngredientId, Recipe: r)))
        .ToLookup(x => x.IngredientId, x => x.Recipe);

    /// <summary>The recipe's ingredients that are not in stock («Немає: …»), in recipe order.</summary>
    public static IReadOnlyList<IngredientDto> OutOfStock(RecipeDto recipe, Func<Guid, IngredientDto?> lookup) =>
        [.. recipe.Items.Select(i => lookup(i.IngredientId)).OfType<IngredientDto>().Where(i => !i.InStock)];

    private static int LineOrder(CosmeticLine line) =>
        Categories.Lines.Select(l => l.Line).ToList().IndexOf(line);

    private static int CategoryOrder(IngredientDto i, int lineOrder) =>
        Categories.For(Categories.Lines[lineOrder].Line).Select(c => c.Key).ToList().IndexOf(i.Category);
}
