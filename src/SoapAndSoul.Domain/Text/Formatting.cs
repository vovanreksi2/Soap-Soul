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

    /// <summary>Batch weight: switches to кг / л from 1000.</summary>
    public static string Weight(decimal value, CosmeticLine line)
    {
        var unit = Categories.CapacityUnit(line);
        if (value < 1000) return Number(value) + " " + unit.Label();
        return Number(value / 1000) + (unit == MeasureUnit.Gram ? " кг" : " л");
    }

    /// <summary>
    /// What to measure for a batch: the total in large print («1,2 кг», «72 крап») and how it was worked out
    /// («12 крап × 6 ≈ 3,6 мл»; drops also in millilitres from 1 мл).
    /// </summary>
    public static BatchAmountText BatchAmount(decimal perPiece, MeasureUnit unit, int pieces)
    {
        var total = perPiece * pieces;
        var big = total >= 1000 && unit is MeasureUnit.Gram or MeasureUnit.Milliliter
            ? Number(total / 1000) + (unit == MeasureUnit.Gram ? " кг" : " л")
            : Amount(total, unit);
        var ml = unit == MeasureUnit.Drop && total >= Units.DropsPerMilliliter
            ? " ≈ " + Amount(total / Units.DropsPerMilliliter, MeasureUnit.Milliliter)
            : "";
        return new(big, $"{Amount(perPiece, unit)} × {pieces}{ml}");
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
}

/// <param name="Total">«1,2 кг».</param>
/// <param name="Working">«200 г × 6».</param>
public sealed record BatchAmountText(string Total, string Working);
