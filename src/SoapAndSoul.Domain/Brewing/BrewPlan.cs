using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Brewing;

/// <summary>One ingredient of a recipe as it is used when making a batch.</summary>
/// <param name="PerPiece">Amount for one piece, in the ingredient's unit; for a <see cref="CategoryDefinition.PerBatch"/> category it is the amount of the whole batch.</param>
public sealed record BrewItem(IngredientDto Ingredient, CategoryDefinition Category, decimal PerPiece);

/// <summary>
/// What making a batch involves: the checklist of what goes in, and the reusable items (the mold), which are not
/// used up and so are neither ticked off nor marked «Закінчилось».
/// </summary>
public sealed record BrewPlan(IReadOnlyList<BrewItem> Checklist, IReadOnlyList<BrewItem> Reusable)
{
    /// <summary>Rows in slot order (recipe order within a slot); ingredients that no longer exist are left out.</summary>
    public static BrewPlan For(RecipeDto recipe, Func<Guid, IngredientDto?> lookup)
    {
        var items = Categories.For(recipe.Line)
            .SelectMany(c => recipe.Items
                .Select(i => (Ingredient: lookup(i.IngredientId), i.Amount))
                .Where(x => x.Ingredient?.Category == c.Key)
                .Select(x => new BrewItem(x.Ingredient!, c, x.Amount)))
            .ToList();
        return new([.. items.Where(i => !i.Category.Amortized)], [.. items.Where(i => i.Category.Amortized)]);
    }
}
