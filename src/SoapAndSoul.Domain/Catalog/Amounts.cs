using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Catalog;

/// <summary>
/// The step rule of the amount buttons («−»/«+» on a recipe item and in the amount panel): how far one tap moves an
/// amount, which depends on the value and the unit. Drops, pieces and pairs always move by 1; grams and millilitres by a
/// smaller step for small values, so a 1 г pigment can be nudged and 200 г of base is not.
/// </summary>
public static class Amounts
{
    /// <summary>How many fine steps the panel's coarse buttons move.</summary>
    public const int CoarseFactor = 5;

    /// <summary>The most chips the amount panel offers under «Швидко:».</summary>
    public const int MaxPresets = 5;

    private static bool IsCounted(MeasureUnit unit) => unit is MeasureUnit.Drop or MeasureUnit.Piece or MeasureUnit.Pair;

    /// <summary>The smallest amount the buttons go down to; «−» never reaches 0 (removing is a separate action).</summary>
    public static decimal Min(MeasureUnit unit) => IsCounted(unit) ? 1 : 0.1m;

    /// <summary>The step of «+» at this value: below 1 → 0,1; below 10 → 0,5; below 50 → 1; below 200 → 5; otherwise 10.</summary>
    public static decimal Fine(MeasureUnit unit, decimal value) => IsCounted(unit) ? 1 : value switch
    {
        < 1 => 0.1m,
        < 10 => 0.5m,
        < 50 => 1,
        < 200 => 5,
        _ => 10,
    };

    /// <summary>
    /// The step of «−»: the step of the range just below the value, so 50 goes to 49 and 20 to 19, not to 45 or 15.
    /// The panel labels its «−» buttons with it.
    /// </summary>
    public static decimal FineBelow(MeasureUnit unit, decimal value) => IsCounted(unit) ? 1 : value switch
    {
        <= 1 => 0.1m,
        <= 10 => 0.5m,
        <= 50 => 1,
        <= 200 => 5,
        _ => 10,
    };

    /// <summary>Moves up by <paramref name="steps"/> fine steps, snapping a typed value (12,3) onto the grid first.</summary>
    public static decimal Up(MeasureUnit unit, decimal value, int steps = 1)
    {
        var step = Fine(unit, value);
        return Math.Floor(value / step) * step + steps * step;
    }

    /// <summary>
    /// Moves down by <paramref name="steps"/> steps of the range below; never below <see cref="Min"/> and never up:
    /// a value at or below the minimum stays as it is.
    /// </summary>
    public static decimal Down(MeasureUnit unit, decimal value, int steps = 1)
    {
        var min = Min(unit);
        if (value <= min) return value;
        var step = FineBelow(unit, value);
        return Math.Max(min, Math.Ceiling(value / step) * step - steps * step);
    }

    /// <summary>
    /// The chips of the amount panel: the ingredient's typical portion and the amounts it has in the line's other
    /// recipes, distinct and sorted. More than <see cref="MaxPresets"/>: the typical portion and the most frequent others.
    /// </summary>
    public static IReadOnlyList<decimal> Presets(IngredientDto ingredient, IEnumerable<RecipeDto> lineRecipes, Guid currentRecipeId)
    {
        // An amount typed by hand has no typical portion: the stored value is not a chip.
        var typical = Categories.Definition(ingredient.Category)?.TypicalOf(ingredient.TypicalAmount) ?? ingredient.TypicalAmount;
        var others = lineRecipes
            .Where(r => r.Id != currentRecipeId)
            .SelectMany(r => r.Items.Where(i => i.IngredientId == ingredient.Id && i.Amount > 0).Select(i => i.Amount))
            .GroupBy(a => a)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Select(g => g.Key)
            .Where(a => a != typical)
            .ToList();
        var chips = new List<decimal>();
        if (typical > 0) chips.Add(typical);
        chips.AddRange(others.Take(MaxPresets - chips.Count));
        chips.Sort();
        return chips;
    }
}
