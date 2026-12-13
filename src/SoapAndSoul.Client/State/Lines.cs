using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Client.State;

/// <summary>URL segments for the cosmetic lines (<c>/{slug}</c>, see <see cref="Categories.Lines"/>).</summary>
public static class Lines
{
    public static readonly CosmeticLine[] All = [.. Categories.Lines.Select(l => l.Line)];

    public static string Slug(CosmeticLine line) => Categories.Line(line).Slug;

    public static CosmeticLine? FromSlug(string? slug) => Categories.Lines.FirstOrDefault(l => l.Slug == slug)?.Line;

    public static string ListUrl(CosmeticLine line) => Slug(line);

    /// <summary>The pantry's address segment: <c>/pantry</c> for every line, <c>/pantry/{slug}</c> for one (no line may use this slug).</summary>
    public const string PantrySlug = "pantry";

    public static string PantryUrl(CosmeticLine? line = null) => line is { } l ? $"{PantrySlug}/{Slug(l)}" : PantrySlug;

    public static string RecipeUrl(CosmeticLine line, Guid id) => $"{Slug(line)}/recipes/{id}";

    public static string BrewUrl(CosmeticLine line, Guid id) => RecipeUrl(line, id) + "/brew";

    /// <summary>The line's colour as a CSS custom property (<c>--line-hue</c>, see <see cref="LineDefinition.Hue"/>).</summary>
    public static string HueStyle(CosmeticLine line) => FormattableString.Invariant($"--line-hue:{Categories.Line(line).Hue}");
}
