namespace SoapAndSoul.Domain.Catalog;

/// <summary>Everything that differs between cosmetic lines, in one place (see <see cref="Categories.Lines"/>).</summary>
/// <param name="Slug">URL segment: /soap, /perfume, /candle.</param>
/// <param name="Base">The base category, whose amount follows the mold, bottle or container.</param>
/// <param name="CapacityUnit">Unit of the recipe weight and of the capacity of the mold, bottle or container.</param>
/// <param name="CapacityLabel">Label of the capacity field (mold, bottle or container) in the ingredient form.</param>
/// <param name="Measure">What the recipe weight is called: «Вага» or «Об’єм» (as in «Вага 1 шт»).</param>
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
    string Measure,
    string MeasureIcon,
    LineWords Words,
    ArtShape Shape,
    int Hue,
    IReadOnlyList<CategoryDefinition> Categories);

/// <summary>How making a batch is called: soap is boiled, perfume is mixed, a candle is made.</summary>
/// <param name="Make">Button: «Зварити».</param>
/// <param name="Session">Heading of the brewing screen: «Варіння».</param>
/// <param name="Past">Last batch line: «Варили 5 дн. тому».</param>
/// <param name="Done">Finish button: «Партію зварено».</param>
/// <param name="Finished">Title of the finished brewing picture: «Мило готове».</param>
public sealed record LineWords(string Make, string Session, string Past, string Done, string Finished, string MakeIcon);
