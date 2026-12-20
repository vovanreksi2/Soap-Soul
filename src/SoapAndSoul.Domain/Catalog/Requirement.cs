namespace SoapAndSoul.Domain.Catalog;

/// <summary>
/// One thing a recipe needs (see <see cref="SoapAndSoul.Domain.Catalog.Categories.Requirements"/>): a required category, or a «one of» group of the line
/// (<see cref="LineDefinition.OneOf"/>), which any one of its categories fills. The categories are in line order.
/// </summary>
public sealed record Requirement(IReadOnlyList<CategoryDefinition> Categories)
{
    /// <summary>A «one of» group rather than a single required category. Not used yet; kept for #44.</summary>
    public bool IsGroup => Categories.Count > 1;
}

/// <summary>A slot of the recipe screen, in <see cref="SoapAndSoul.Domain.Catalog.Categories.SlotOrder"/>.</summary>
/// <param name="Needed">Shown in the recipe even while empty: a required category, or a member of a «one of» group nothing
/// fills yet. An empty slot that is not needed is offered under «Додати за бажанням».</param>
public sealed record CategorySlot(CategoryDefinition Category, bool Needed);
