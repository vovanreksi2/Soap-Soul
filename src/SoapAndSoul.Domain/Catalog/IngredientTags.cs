using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using SoapAndSoul.Domain.Text;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Catalog;

/// <summary>A kind of tag filter a category offers in the picker; each kind is one row of chips.</summary>
public enum TagFilter
{
    /// <summary>The ingredient's stored colour: a palette name, «Свій колір» or «Без кольору».</summary>
    Color,
    /// <summary>The material of a mold, read from its name.</summary>
    Material,
    /// <summary>The capacity band of a mold.</summary>
    Size,
}

/// <summary>
/// Tags derived from what an ingredient already stores (its colour, name and capacity): no model field, no migration.
/// Which filters a category has is its data (<see cref="CategoryDefinition.TagFilters"/>), never a branch on a line.
/// </summary>
public static class IngredientTags
{
    public const string CustomColor = "Свій колір";
    public const string NoColor = "Без кольору";
    public const string OtherMaterial = "Інший";

    private sealed record MaterialRule(Regex Stems, string Tag);

    private static MaterialRule Rule(string stems, string tag) => new(WordStems.Create(stems), tag);

    /// <summary>
    /// Stems at the start of a word; the first rule that matches wins, so «Силіконова пластина» is silicone (a plate is a shape, not a material,
    /// and there is no rule for it).
    /// </summary>
    private static readonly MaterialRule[] Materials =
    [
        Rule("силікон|еліт", "Силікон"),
        Rule("пластик", "Пластик"),
        Rule("дерев", "Дерево"),
    ];

    /// <summary>The upper bounds of the capacity bands (a value on a bound belongs to the band above it), in the unit of the line's capacity.</summary>
    private static readonly decimal[] SizeBounds = [50m, 100m, 150m];

    private static readonly ConcurrentDictionary<string, string[]> SizeLabels = new();

    /// <summary>The chips of a filter in display order: the palette then «Свій колір», «Без кольору»; the materials then «Інший»; the bands.</summary>
    public static IReadOnlyList<string> Tags(TagFilter filter, CategoryDefinition category) => filter switch
    {
        TagFilter.Color => [.. Palette.Colors.Select(c => c.Name), CustomColor, NoColor],
        TagFilter.Material => [.. Materials.Select(m => m.Tag), OtherMaterial],
        TagFilter.Size => SizeTags(Categories.CapacityUnit(category.Line).Label()),
        _ => [],
    };

    /// <summary>The accessible name of a chip row (rows have no visible label; «Колір» is reserved for the picture colour).</summary>
    public static string GroupLabel(TagFilter filter) => filter switch
    {
        TagFilter.Color => "Відтінок",
        TagFilter.Material => "Матеріал",
        TagFilter.Size => "Розмір",
        _ => "",
    };

    /// <summary>The tag of an ingredient for a filter, or null when it has none (a mold without a capacity has no size).</summary>
    public static string? Of(TagFilter filter, CategoryDefinition category, IngredientDto ingredient) => filter switch
    {
        TagFilter.Color => ColorOf(ingredient.Color),
        TagFilter.Material => MaterialOf(ingredient.Name),
        TagFilter.Size => ingredient.Capacity is { } c ? SizeOf(c, Categories.CapacityUnit(category.Line).Label()) : null,
        _ => null,
    };

    /// <summary>Only a colour that passed <see cref="Palette.IsValid"/> counts; anything else is «Без кольору».</summary>
    public static string ColorOf(string? hex)
    {
        if (!Palette.IsValid(hex)) return NoColor;
        var named = Palette.Colors.FirstOrDefault(c => string.Equals(c.Hex, hex, StringComparison.OrdinalIgnoreCase));
        return named?.Name ?? CustomColor;
    }

    /// <summary>The material from the name; a name that makes a rule time out is «Інший».</summary>
    public static string MaterialOf(string name)
    {
        try
        {
            foreach (var rule in Materials)
                if (rule.Stems.IsMatch(name)) return rule.Tag;
        }
        catch (RegexMatchTimeoutException)
        {
        }
        return OtherMaterial;
    }

    /// <summary>The band of a capacity, or null for zero or less (no capacity, no size).</summary>
    public static string? SizeOf(decimal capacity, string unit) =>
        capacity > 0 ? SizeTags(unit)[SizeBounds.Count(b => capacity >= b)] : null;

    /// <summary>«До 50 г», «50–100 г», «100–150 г», «Від 150 г», built from <see cref="SizeBounds"/>.</summary>
    private static string[] SizeTags(string unit) => SizeLabels.GetOrAdd(unit, u =>
    {
        var bounds = SizeBounds.Select(Formatting.Number).ToArray();
        return
        [
            $"До {bounds[0]} {u}",
            .. bounds.Zip(bounds.Skip(1), (low, high) => $"{low}–{high} {u}"),
            $"Від {bounds[^1]} {u}",
        ];
    });
}
