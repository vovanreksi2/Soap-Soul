namespace SoapAndSoul.Domain.Catalog;

/// <summary>Everything that differs between cosmetic lines, in one place (see <see cref="Categories.Lines"/>).</summary>
/// <param name="Slug">URL segment: /soap, /perfume, /candle.</param>
/// <param name="Base">The base category, whose amount follows the mold, bottle or container.</param>
/// <param name="CapacityUnit">Unit of the recipe weight and of the capacity of the mold, bottle or container.</param>
/// <param name="CapacityLabel">Label of the capacity field (mold, bottle or container) in the ingredient form.</param>
/// <param name="Measure">What the recipe weight is called: «Вага» or «Об’єм» (as in «Вага 1 шт»). Null for a line whose
/// products have no weight (candles): its recipes keep none and no screen asks for it (<see cref="HasWeight"/>).</param>
/// <param name="MeasureIcon">Icon shown with it.</param>
/// <param name="Shape">Silhouette of the brewing picture (it decides how the batch looks when finished).</param>
/// <param name="Hue">The line's colour, an OKLCH hue in degrees (candles honey, soap aqua, perfume orchid). Inside the line's
/// screens and sheets the app re-points its accent ramp, the gradient's second stop and the look tokens derived from them
/// to this hue (buttons, selected states, bars, washes, photo placeholders); never the focus ring, warnings, errors or the
/// brewing picture's own colours. Screens with no line stay lavender.</param>
/// <param name="Categories">The line's ingredient categories, in display order.</param>
public sealed record LineDefinition(
    CosmeticLine Line,
    string Slug,
    string Label,
    string Icon,
    CategoryKey Base,
    MeasureUnit CapacityUnit,
    string CapacityLabel,
    string? Measure,
    string MeasureIcon,
    LineWords Words,
    ArtShape Shape,
    int Hue,
    IReadOnlyList<CategoryDefinition> Categories)
{
    /// <summary>Whether a recipe of this line has a weight (or volume) of one piece.</summary>
    public bool HasWeight => Measure is not null;

    /// <summary>
    /// The weight a recipe of this line keeps: none for a line without one, whatever was given, otherwise the value (0 when
    /// none was given). Every write of a recipe's weight goes through it.
    /// </summary>
    public decimal? WeightOf(decimal? weight) => HasWeight ? weight ?? 0 : null;

    /// <summary>
    /// «One of» groups of the line's categories: a recipe needs at least one category of each group (soap: a fragrance or an
    /// essential oil). A member is not <see cref="CategoryDefinition.Required"/> on its own, a group has at least two members
    /// and a key is in at most one group (a domain test keeps that). Read through <see cref="SoapAndSoul.Domain.Catalog.Categories.Requirements"/>.
    /// Not the same rule as <see cref="SoapAndSoul.Domain.Catalog.Categories.ExclusiveWith"/>: a group says what is needed, not what cannot be combined.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<CategoryKey>> OneOf { get; init; } = [];
}

/// <summary>How making a batch is called: soap is boiled, perfume is mixed, a candle is made.</summary>
/// <param name="Make">Button: «Зварити».</param>
/// <param name="Session">Heading of the brewing screen: «Варіння».</param>
/// <param name="Past">Last batch line: «Варили 5 дн. тому».</param>
/// <param name="Done">Finish button: «Партію зварено».</param>
/// <param name="Finished">Title of the finished brewing picture: «Мило готове».</param>
public sealed record LineWords(string Make, string Session, string Past, string Done, string Finished, string MakeIcon);
