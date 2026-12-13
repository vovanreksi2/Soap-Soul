using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Shopping;

/// <summary>What a recipe lacks, derived from the stock flag.</summary>
public static class ShoppingList
{
    /// <summary>The recipe's ingredients that are not in stock («Немає: …»), in recipe order.</summary>
    public static IReadOnlyList<IngredientDto> OutOfStock(RecipeDto recipe, Func<Guid, IngredientDto?> lookup) =>
        [.. recipe.Items.Select(i => lookup(i.IngredientId)).OfType<IngredientDto>().Where(i => !i.InStock)];
}
