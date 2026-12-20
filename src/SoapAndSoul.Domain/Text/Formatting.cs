using System.Globalization;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Text;

/// <summary>uk-UA number formatting that does not depend on ICU (the client runs with invariant globalization).</summary>
public static class Formatting
{
    private static readonly NumberFormatInfo Uk = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = " ",
        NegativeSign = "−",
    };

    /// <summary>Two decimals below 10, whole numbers above: "0,18", "4,5", "156".</summary>
    public static string Number(decimal n)
    {
        var rounded = Math.Round(n, Math.Abs(n) < 10 ? 2 : 0, MidpointRounding.AwayFromZero);
        return rounded.ToString("#,0.##", Uk);
    }

    public static string Money(decimal n) => Number(n) + " грн";

    public static string Amount(decimal n, MeasureUnit unit) => Number(n) + " " + unit.Label();

    /// <summary>Plain value for an &lt;input type=number&gt; (dot separator, no grouping).</summary>
    public static string Input(decimal n) => n.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The exact value with a decimal comma («5,5», «12,3»), for amounts that are stepped or typed rather than measured.</summary>
    public static string Plain(decimal n) => Input(n).Replace('.', ',');

    /// <summary>A pack's size in the units it is bought in, «50 мл», «1 кг» (drops are bought in millilitres).</summary>
    public static string PackQuantity(decimal quantity, MeasureUnit unit) => Measured(quantity, unit.PurchaseUnit());

    /// <summary>A pack as bought, «10 мл за 120 грн».</summary>
    public static string Purchase(PackDto pack, MeasureUnit unit) => $"{PackQuantity(pack.Quantity, unit)} за {Money(pack.Price)}";

    /// <summary>The part of the grey line after the site: «оновлено вчора» or «немає на сайті».</summary>
    public static string PackSourceStatus(PackSourceDto source, DateTimeOffset now, TimeZoneInfo zone) =>
        source.Gone ? "немає на сайті" : Refreshed(source.RefreshedAt, now, zone);

    /// <summary>«оновлено вчора»: when prices were last read from a site.</summary>
    public static string Refreshed(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone) => "оновлено " + DaysAgo(at, now, zone);

    /// <summary>Batch weight: switches to кг / л from 1000.</summary>
    public static string Weight(decimal value, CosmeticLine line) => Measured(value, Categories.CapacityUnit(line));

    /// <summary>
    /// A quantity someone will weigh out: г / мл switch to кг / л from 1000, and a decimal is kept from 10 as well
    /// («17,5 г», «12,6 кг»), where <see cref="Number"/> would round it away.
    /// </summary>
    private static string Measured(decimal value, MeasureUnit unit)
    {
        var large = value >= 1000 && unit is MeasureUnit.Gram or MeasureUnit.Milliliter;
        var n = large ? value / 1000 : value;
        var text = Math.Round(n, Math.Abs(n) < 10 ? 2 : 1, MidpointRounding.AwayFromZero).ToString("#,0.##", Uk);
        return text + " " + (large ? (unit == MeasureUnit.Gram ? "кг" : "л") : unit.Label());
    }

    /// <summary>
    /// What to measure for a batch: the total in large print («1,2 кг», «72 крап») and how it was worked out
    /// («12 крап × 6 ≈ 3,6 мл»; drops also in millilitres from 1 мл).
    /// An amount for the whole batch (consumables) is the same for any count: «2 пар» over «на партію».
    /// </summary>
    public static BatchAmountText BatchAmount(decimal perPiece, MeasureUnit unit, int pieces, bool perBatch = false)
    {
        if (perBatch) return new(Measured(perPiece, unit), "на партію");
        var total = perPiece * pieces;
        var ml = unit == MeasureUnit.Drop && total >= Units.DropsPerMilliliter
            ? " ≈ " + Amount(total / Units.DropsPerMilliliter, MeasureUnit.Milliliter)
            : "";
        return new(Measured(total, unit), $"{Amount(perPiece, unit)} × {pieces}{ml}");
    }

    /// <summary>«сьогодні», «вчора», «5 дн. тому», by calendar days in <paramref name="zone"/> (daylight saving included).</summary>
    public static string DaysAgo(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var days = (TimeZoneInfo.ConvertTime(now, zone).Date - TimeZoneInfo.ConvertTime(at, zone).Date).Days;
        return days switch
        {
            <= 0 => "сьогодні",
            1 => "вчора",
            _ => $"{days} дн. тому",
        };
    }

    /// <summary>«Варили 5 дн. тому · 6 шт» (in the line's words), or null before the first batch.</summary>
    public static string? LastBatch(RecipeDto recipe, DateTimeOffset now, TimeZoneInfo zone) => recipe.LastBatch is { } last
        ? $"{Categories.Line(recipe.Line).Words.Past} {DaysAgo(last.BrewedAt, now, zone)} · {last.Pieces} шт"
        : null;

    /// <summary>What a recipe needs, as a list names it: «Основа»; a «one of» group as «Запашка або ефірна олія».</summary>
    public static string RequirementLabel(Requirement requirement) =>
        string.Join(" або ", requirement.Categories.Select((c, i) => i == 0 ? c.Label : c.Label.ToLowerInvariant()));

    /// <summary>«Не обрано: основа, барвник, запашка або ефірна олія, пакування»: the labels lower case, as inside a sentence.</summary>
    public static string NotChosen(IEnumerable<Requirement> missing) =>
        "Не обрано: " + string.Join(", ", missing.Select(r => RequirementLabel(r).ToLowerInvariant()));

    /// <summary>«1 рецепт», «3 рецепти», «5 рецептів», «11 рецептів», «21 рецепт».</summary>
    public static string Recipes(int count)
    {
        var (ones, tens) = (Math.Abs(count) % 10, Math.Abs(count) % 100);
        var word = ones == 1 && tens != 11 ? "рецепт"
            : ones is >= 2 and <= 4 && tens is < 12 or > 14 ? "рецепти"
            : "рецептів";
        return $"{count.ToString("#,0", Uk)} {word}";
    }

    /// <summary>«1 інгредієнт», «3 інгредієнти», «5 інгредієнтів», «11 інгредієнтів», «21 інгредієнт».</summary>
    public static string Ingredients(int count)
    {
        var (ones, tens) = (Math.Abs(count) % 10, Math.Abs(count) % 100);
        var word = ones == 1 && tens != 11 ? "інгредієнт"
            : ones is >= 2 and <= 4 && tens is < 12 or > 14 ? "інгредієнти"
            : "інгредієнтів";
        return $"{count.ToString("#,0", Uk)} {word}";
    }
}

/// <param name="Total">«1,2 кг».</param>
/// <param name="Working">«200 г × 6».</param>
public sealed record BatchAmountText(string Total, string Working);
