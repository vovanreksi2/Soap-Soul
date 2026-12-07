namespace SoapAndSoul.Domain.Catalog;

/// <summary>A named colour an ingredient can have on the brewing picture.</summary>
/// <param name="Hex">Upper case <c>#RRGGBB</c>.</param>
public sealed record PaletteColor(string Name, string Hex);

/// <summary>
/// Ingredient colours for the brewing picture. Any well-formed <c>#RRGGBB</c> is a valid colour, but the form offers
/// these soft ones, which match the art. A colour reaches a <c>style</c> attribute only after <see cref="IsValid"/>.
/// </summary>
public static class Palette
{
    public const int HexLength = 7;

    public static readonly IReadOnlyList<PaletteColor> Colors =
    [
        new("Білий", "#F7F4F0"),
        new("Кремовий", "#F3EAD9"),
        new("Медовий", "#E7B765"),
        new("Золотий", "#C9A64A"),
        new("Персиковий", "#F2B48C"),
        new("Рожевий", "#E39BC4"),
        new("Червоний", "#D9665B"),
        new("Бузковий", "#B49BE6"),
        new("Фіолетовий", "#8E6AD8"),
        new("Синій", "#5B78D8"),
        new("Зелений", "#7FAE6A"),
        new("Коричневий", "#8B5E3C"),
    ];

    /// <summary>Whether a category with this art role takes a colour: the roles that are drawn with one.</summary>
    public static bool UsesColor(ArtRole role) => role is ArtRole.Fill or ArtRole.Tint or ArtRole.Inclusion or ArtRole.Decor;

    /// <summary>
    /// Strict: a leading <c>#</c> and exactly six ASCII hex digits, nothing else. Deliberately not a regular
    /// expression: <c>\d</c> matches other scripts' digits and <c>$</c> accepts a trailing newline.
    /// </summary>
    public static bool IsValid(string? hex)
    {
        if (hex is null || hex.Length != HexLength || hex[0] != '#') return false;
        for (var i = 1; i < HexLength; i++)
        {
            var c = hex[i];
            if (!(c is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f')) return false;
        }
        return true;
    }

    /// <summary>The colour in its stored form (upper case), or <c>null</c> when empty.</summary>
    public static string? Normalize(string? hex) => string.IsNullOrEmpty(hex) ? null : hex.ToUpperInvariant();

    /// <summary>The palette name of a colour, or <c>null</c> for a colour of the user's own.</summary>
    public static string? NameOf(string? hex) =>
        Colors.FirstOrDefault(c => string.Equals(c.Hex, hex, StringComparison.OrdinalIgnoreCase))?.Name;
}
