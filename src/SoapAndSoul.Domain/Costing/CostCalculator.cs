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

    public static decimal ItemCost(IngredientDto ingredient, decimal amount) => UnitPrice(ingredient) * amount;

    /// <summary>Cost of one piece. Items whose ingredient no longer exists are ignored.</summary>
    public static decimal RecipeCost(IEnumerable<RecipeItemDto> items, Func<Guid, IngredientDto?> lookup) =>
        items.Sum(item => lookup(item.IngredientId) is { } i ? ItemCost(i, item.Amount) : 0);

    public static decimal RecipeCost(RecipeDto recipe, Func<Guid, IngredientDto?> lookup) =>
        RecipeCost(recipe.Items, lookup);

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
