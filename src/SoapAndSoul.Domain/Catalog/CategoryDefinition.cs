namespace SoapAndSoul.Domain.Catalog;

/// <param name="Art">What the category adds to the brewing picture.</param>
/// <param name="Caption">What the picture says once an ingredient of this category is ticked.</param>
/// <param name="Single">At most one ingredient of this category per recipe.</param>
/// <param name="HasCapacity">Mold / bottle / container: its capacity sets the recipe weight and the base amount.</param>
/// <param name="Amortized">The item is reused: its price is spread over <c>UsesPerItem</c> recipes.</param>
/// <param name="PerBatch">The amount is for the whole batch, not for one piece: its cost per piece is shared by the pieces of the batch, and it is ticked once on the checklist.</param>
/// <param name="AmountByHand">The amount is typed in each recipe: the form has no portion, a new item starts at 0 unless the vessel sets it, the stored TypicalAmount is unused.</param>
public sealed record CategoryDefinition(
    CategoryKey Key,
    CosmeticLine Line,
    string Label,
    string Icon,
    IReadOnlyList<MeasureUnit> Units,
    bool Required,
    string Hint,
    ArtRole Art,
    string Caption,
    bool Single = false,
    bool HasCapacity = false,
    bool Amortized = false,
    bool PerBatch = false,
    bool AmountByHand = false)
{
    /// <summary>
    /// The tag filters the picker offers, one chip row each, in this order (see <see cref="IngredientTags"/>). Plain data of the category:
    /// colour only for the dyes, material and size for the mold; none by default.
    /// </summary>
    public IReadOnlyList<TagFilter> TagFilters { get; init; } = [];

    /// <summary>The category of the same line this one cannot be combined with: a new pick removes the other. Set on both sides.</summary>
    public CategoryKey? ExclusiveWith { get; init; }

    public MeasureUnit DefaultUnit => Units[0];

    /// <summary>The typical amount of an ingredient of this category: an amount typed by hand has none, whatever is stored.</summary>
    public decimal TypicalOf(decimal storedTypicalAmount) => AmountByHand ? 0 : storedTypicalAmount;
}
