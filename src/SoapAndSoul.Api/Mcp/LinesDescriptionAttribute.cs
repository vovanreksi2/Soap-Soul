using System.ComponentModel;
using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Api.Mcp;

/// <summary>
/// A tool or parameter description whose line-dependent words come from <see cref="Categories.Lines"/>, so a new
/// line shows up in the tool descriptions without editing them. Tokens: <c>{lines}</c> (Candle, Soap or Perfume),
/// <c>{vessels}</c> (Container, CandleMold, Mold, Bottle), <c>{capacities}</c> (Container (g), CandleMold (g), ...) and
/// <c>{reused}</c> (the categories whose price is spread over many recipes: CandleMold/Mold) and
/// <c>{perbatch}</c> (the categories whose amount is for the whole batch: Tools) and
/// <c>{byhand}</c> (the categories whose amount is typed in each recipe: Wax/Dye/CandleFragrance) and
/// <c>{weightless}</c> (the lines whose recipes have no weight of a piece: Candle recipes) and
/// <c>{exclusive}</c> (the categories that exclude each other, by line: Container and CandleMold in Candle; ...).
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Parameter)]
public sealed class LinesDescriptionAttribute(string template) : DescriptionAttribute
{
    private string? _description;

    public override string Description => _description ??= Expand(template);

    private static string Expand(string template) => template
        .Replace("{lines}", Join(Categories.Lines.Select(l => l.Line.ToString())), StringComparison.Ordinal)
        .Replace("{vessels}", Join(Vessels().Select(v => v.Category.Key.ToString()).Distinct(), "/"), StringComparison.Ordinal)
        .Replace("{capacities}", Join(Vessels().Select(v => $"{v.Category.Key} ({Unit(v.Line.CapacityUnit)})")), StringComparison.Ordinal)
        .Replace("{colored}", Join(Categories.Lines.SelectMany(l => l.Categories).Where(c => Palette.UsesColor(c.Art)).Select(c => c.Key.ToString()).Distinct(), "/"), StringComparison.Ordinal)
        .Replace("{palette}", string.Join(", ", Palette.Colors.Select(c => $"{c.Name} {c.Hex}")), StringComparison.Ordinal)
        .Replace("{perbatch}", Join(Categories.Lines.SelectMany(l => l.Categories).Where(c => c.PerBatch).Select(c => c.Key.ToString()).Distinct(), "/"), StringComparison.Ordinal)
        .Replace("{byhand}", Join(Categories.Lines.SelectMany(l => l.Categories).Where(c => c.AmountByHand).Select(c => c.Key.ToString()).Distinct(), "/"), StringComparison.Ordinal)
        .Replace("{weightless}", Join(Categories.Lines.Where(l => !l.HasWeight).Select(l => l.Line + " recipes")), StringComparison.Ordinal)
        .Replace("{reused}", Join(Categories.Lines.SelectMany(l => l.Categories).Where(c => c.Amortized).Select(c => c.Key.ToString()).Distinct(), "/"), StringComparison.Ordinal)
        .Replace("{exclusive}", string.Join("; ", Exclusive()), StringComparison.Ordinal);

    /// <summary>"A and B in Line" for each pair of <see cref="CategoryDefinition.ExclusiveWith"/>, in line and category order.</summary>
    private static IEnumerable<string> Exclusive() =>
        from l in Categories.Lines
        let keys = l.Categories.Select(c => c.Key).ToList()
        from c in l.Categories
        where c.ExclusiveWith is { } other && keys.IndexOf(c.Key) < keys.IndexOf(other)
        select $"{c.Key} and {c.ExclusiveWith} in {l.Line}";

    private static IEnumerable<(LineDefinition Line, CategoryDefinition Category)> Vessels() =>
        Categories.Lines.SelectMany(l => l.Categories.Where(c => c.HasCapacity).Select(c => (l, c)));

    private static string Unit(MeasureUnit unit) => unit switch
    {
        MeasureUnit.Gram => "g",
        MeasureUnit.Milliliter => "ml",
        _ => unit.ToString().ToLowerInvariant(),
    };

    /// <summary>"A, B or C" (or "A/B/C" with a separator).</summary>
    private static string Join(IEnumerable<string> items, string? separator = null)
    {
        var list = items.ToList();
        if (separator is not null) return string.Join(separator, list);
        return list.Count < 2 ? string.Join("", list) : $"{string.Join(", ", list[..^1])} or {list[^1]}";
    }
}
