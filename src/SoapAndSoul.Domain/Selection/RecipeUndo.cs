using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Domain.Selection;

/// <summary>
/// Takes back one action on a recipe (an item removed, replaced, a voice draft applied, a photo replaced) without undoing
/// what was edited since: every part is restored only while the current recipe still holds what the action left there.
/// </summary>
public static class RecipeUndo
{
    /// <param name="before">The recipe before the action.</param>
    /// <param name="after">The recipe right after it.</param>
    /// <param name="current">The recipe now.</param>
    /// <param name="lookup">Resolves ingredients, to check the result (a result that is not valid is not applied).</param>
    /// <returns>The recipe with the action taken back; <paramref name="current"/> when nothing can be restored safely.</returns>
    public static RecipeDto Revert(RecipeDto before, RecipeDto after, RecipeDto current, Func<Guid, IngredientDto?> lookup)
    {
        var result = current;
        if (current.Name == after.Name) result = result with { Name = before.Name };
        if (current.Description == after.Description) result = result with { Description = before.Description };
        if (current.TimeMinutes == after.TimeMinutes) result = result with { TimeMinutes = before.TimeMinutes };
        if (current.Weight == after.Weight) result = result with { Weight = before.Weight };
        if (current.PhotoUrl == after.PhotoUrl) result = result with { PhotoUrl = before.PhotoUrl };
        result = result with { Items = RevertItems(before.Items, after.Items, current.Items) };
        if (result == current) return current;
        return RecipeValidator.Validate(result, lookup).IsValid ? result : current;
    }

    private static List<RecipeItemDto> RevertItems(
        IReadOnlyList<RecipeItemDto> before, IReadOnlyList<RecipeItemDto> after, IReadOnlyList<RecipeItemDto> current)
    {
        var items = current.ToList();
        var beforeById = before.ToDictionary(i => i.IngredientId);
        var afterById = after.ToDictionary(i => i.IngredientId);

        // Added by the action: take out, whatever its amount is now (it was the action's).
        foreach (var added in after.Where(a => !beforeById.ContainsKey(a.IngredientId)))
            items.RemoveAll(i => i.IngredientId == added.IngredientId);

        // Same ingredient, other amount: restore while it still holds the action's amount.
        foreach (var changed in after.Where(a => beforeById.TryGetValue(a.IngredientId, out var b) && b.Amount != a.Amount))
        {
            var index = items.FindIndex(i => i.IngredientId == changed.IngredientId && i.Amount == changed.Amount);
            if (index >= 0) items[index] = items[index] with { Amount = beforeById[changed.IngredientId].Amount };
        }

        // Removed by the action: put back at the old place, unless it came back meanwhile.
        for (var at = 0; at < before.Count; at++)
        {
            var removed = before[at];
            if (afterById.ContainsKey(removed.IngredientId) || items.Any(i => i.IngredientId == removed.IngredientId)) continue;
            items.Insert(Math.Min(at, items.Count), removed);
        }
        return items;
    }
}
