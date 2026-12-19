using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Costing;

public static class CostCalculator
{
    /// <summary>
    /// Price of one unit of <see cref="IngredientDto.Unit"/> as used in a recipe.
    /// Drops are bought in millilitres (1 мл = 20 крап); reusable items (molds) are
    /// spread over <see cref="IngredientDto.UsesPerItem"/> recipes.
    /// </summary>
    public static decimal UnitPrice(MeasureUnit unit, decimal purchaseQuantity, decimal purchasePrice, int usesPerItem = 1)
    {
        if (purchaseQuantity <= 0 || purchasePrice <= 0) return 0;
        var quantity = unit == MeasureUnit.Drop ? purchaseQuantity * Units.DropsPerMilliliter : purchaseQuantity;
        return purchasePrice / quantity / Math.Max(1, usesPerItem);
    }

    /// <summary>The unit price from the chosen pack (the one bought); zero without one.</summary>
    public static decimal UnitPrice(IngredientDto i) => i.ChosenPack() is { } pack
        ? UnitPrice(i.Unit, pack.Quantity, pack.Price, i.UsesPerItem)
        : 0;

    /// <summary>The price of <paramref name="amount"/> of the ingredient as bought, whatever the recipe (not a share per piece).</summary>
    public static decimal PurchaseCost(IngredientDto ingredient, decimal amount) => UnitPrice(ingredient) * amount;

    /// <summary>
    /// The cost of an item per piece of the recipe: an item of a <see cref="CategoryDefinition.PerBatch"/> category
    /// (consumables) has its amount for the whole batch, so its cost is shared by the pieces of the last batch.
    /// </summary>
    public static decimal ItemCost(RecipeDto recipe, IngredientDto ingredient, decimal amount)
    {
        var cost = PurchaseCost(ingredient, amount);
        return Categories.Find(recipe.Line, ingredient.Category) is { PerBatch: true }
            ? cost / Math.Max(1, recipe.NextBatchSize())
            : cost;
    }

    /// <summary>Cost of one piece. Items whose ingredient no longer exists are ignored.</summary>
    public static decimal RecipeCost(RecipeDto recipe, Func<Guid, IngredientDto?> lookup) =>
        recipe.Items.Sum(item => lookup(item.IngredientId) is { } i ? ItemCost(recipe, i, item.Amount) : 0);

    /// <summary>
    /// The materials of a batch of <paramref name="pieces"/> plus its labour: a per-piece item is bought for every piece,
    /// a <see cref="CategoryDefinition.PerBatch"/> one (consumables) once, whatever the count.
    /// </summary>
    public static decimal BatchCost(RecipeDto recipe, Func<Guid, IngredientDto?> lookup, decimal hourlyRate, int pieces)
    {
        var materials = recipe.Items.Sum(item => lookup(item.IngredientId) is { } i
            ? PurchaseCost(i, item.Amount) * (Categories.Find(recipe.Line, i.Category) is { PerBatch: true } ? 1 : pieces)
            : 0);
        return materials + Labour(hourlyRate, recipe) * pieces;
    }

    /// <summary>
    /// Labour of one piece: the hourly rate for the time of one batch, shared by the pieces of the last batch
    /// (<see cref="RecipeDto.NextBatchSize"/>). Zero when no rate or no time is set.
    /// </summary>
    public static decimal Labour(decimal hourlyRate, RecipeDto recipe) =>
        hourlyRate <= 0 || recipe.TimeMinutes <= 0 ? 0 : hourlyRate * recipe.TimeMinutes / 60 / Math.Max(1, recipe.NextBatchSize());

    public static PieceCost PieceCost(RecipeDto recipe, Func<Guid, IngredientDto?> lookup, decimal hourlyRate) =>
        new(RecipeCost(recipe, lookup), Labour(hourlyRate, recipe));
}

/// <summary>The cost of one piece, split into what is bought and the work.</summary>
public readonly record struct PieceCost(decimal Materials, decimal Labour)
{
    public decimal Total => Materials + Labour;
}
