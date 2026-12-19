namespace SoapAndSoul.Domain.Catalog;

/// <param name="Art">What the category adds to the brewing picture.</param>
/// <param name="Caption">What the picture says once an ingredient of this category is ticked.</param>
/// <param name="Single">At most one ingredient of this category per recipe.</param>
/// <param name="HasCapacity">Mold / bottle / container: its capacity sets the recipe weight and the base amount.</param>
/// <param name="Amortized">The item is reused: its price is spread over <c>UsesPerItem</c> recipes.</param>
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
    bool Amortized = false)
{
    /// <summary>Extra tag filters of the category beyond colour (set by name in <see cref="Categories"/>).</summary>
    public IReadOnlyList<TagFilter> Extra { get; init; } = [];

    /// <summary>The tag filters the picker offers, one chip row each, in this order: colour for the categories drawn with one, then <see cref="Extra"/>.</summary>
    public IReadOnlyList<TagFilter> TagFilters =>
        Palette.UsesColor(Art) ? [TagFilter.Color, .. Extra] : Extra;

    public MeasureUnit DefaultUnit => Units[0];
}
