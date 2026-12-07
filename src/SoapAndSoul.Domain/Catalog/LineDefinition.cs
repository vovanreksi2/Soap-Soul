namespace SoapAndSoul.Domain.Catalog;

/// <summary>Everything that differs between cosmetic lines, in one place (see <see cref="Categories.Lines"/>).</summary>
/// <param name="Slug">URL segment: /soap, /perfume.</param>
/// <param name="Base">The base category, whose amount follows the mold or bottle.</param>
/// <param name="CapacityUnit">Unit of the recipe weight and of mold/bottle capacity.</param>
/// <param name="CapacityLabel">Label of the mold/bottle capacity field in the ingredient form.</param>
/// <param name="Shape">Silhouette of the brewing picture (it decides how the batch looks when finished).</param>
/// <param name="Categories">The line's ingredient categories, in display order.</param>
public sealed record LineDefinition(
    CosmeticLine Line,
    string Slug,
    string Label,
    string Icon,
    CategoryKey Base,
    MeasureUnit CapacityUnit,
    string CapacityLabel,
    LineWords Words,
    ArtShape Shape,
    IReadOnlyList<CategoryDefinition> Categories);

/// <summary>How making a batch is called: soap is boiled, perfume is mixed.</summary>
/// <param name="Make">Button: «Зварити».</param>
/// <param name="Session">Heading of the brewing screen: «Варіння».</param>
/// <param name="Past">Last batch line: «Варили 5 дн. тому».</param>
/// <param name="Done">Finish button: «Партію зварено».</param>
/// <param name="Finished">Title of the finished brewing picture: «Мило готове».</param>
public sealed record LineWords(string Make, string Session, string Past, string Done, string Finished);
