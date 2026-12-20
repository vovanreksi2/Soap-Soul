using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Sites;

/// <summary>
/// Reads aromasoap.com.ua: the category listing pages (<c>page-all.html</c>), whose product cards carry the variants (a label and
/// <c>data-price</c>). The only class that knows the site's markup; it ports the scraper that built the seed catalog, so the packs
/// it reads match the seeded ones. A product page is fetched only for a new mold whose weight is not in its name.
/// </summary>
public sealed partial class AromasoapReader(HttpClient http) : ISiteReader
{
    public const string SiteName = "aromasoap.com.ua";
    public const string BaseUrl = "https://www.aromasoap.com.ua/";

    /// <summary>The most product pages fetched in one read, so a first read of a big new range stays quick.</summary>
    public const int MaxProductPages = 20;

    private const int PageParallelism = 4;

    /// <summary>Category pages of the site and the (line, category) each one is.</summary>
    private static readonly (string Slug, CategoryKey Category)[] Pages =
    [
        ("silikonovye-formochki", CategoryKey.Mold),
        ("osnova-dlya-myla", CategoryKey.SoapBase),
        ("krasiteli-glittery-pigmenty", CategoryKey.Pigment),
        ("otdushki-aromatizatory", CategoryKey.Fragrance),
        ("ekstrakty", CategoryKey.Extract),
    ];

    public string Site => SiteName;

    /// <summary>A product card of a listing: its variants are (label, price).</summary>
    public sealed record Card(int Id, string Name, string Url, string? Image, IReadOnlyList<(string Label, decimal Price)> Variants);

    /// <summary>A size read from a label or a name: <c>Amount</c> and <c>Unit</c> ("ml" or "g") are null when there is none.</summary>
    public readonly record struct SizeInfo(decimal? Amount, string? Unit, int Pieces);

    public async Task<IReadOnlyList<SiteProduct>> ReadAsync(Func<string, bool> isNew, ISet<string> noExtraInfo, CancellationToken ct)
    {
        var result = new List<SiteProduct>();
        var pageBudget = MaxProductPages;
        foreach (var (slug, category) in Pages)
        {
            var cards = ParseListing(await GetAsync($"{BaseUrl}ua/{slug}/page-all.html", ct));
            if (cards.Count == 0) throw new HttpRequestException($"No products on the page of «{slug}».");
            // No variants = out of stock, no price. A product page that is not on this site is never used or fetched.
            var products = cards.Where(c => c.Variants.Count > 0 && PackSource.IsUrl(c.Url, SiteName)).ToList();

            if (category == CategoryKey.Mold)
            {
                var capacities = await MoldCapacitiesAsync(products, isNew, noExtraInfo, pageBudget, ct);
                pageBudget -= capacities.Fetched;
                result.AddRange(products.Select(p => Mold(p, capacities.ByUrl.TryGetValue(p.Url, out var capacity) ? capacity : null, isNew(p.Url))).OfType<SiteProduct>());
            }
            else
                result.AddRange(products.Select(p => Convert(category, p)).OfType<SiteProduct>());
        }
        return result;
    }

    /// <summary>
    /// The weight of each new mold that does not name it, from its product page. A page that fails (any way) or names no weight
    /// counts as no weight and goes to <paramref name="noExtraInfo"/>, so later reads spend their pages on other molds.
    /// <paramref name="molds"/> hold only addresses that passed <see cref="PackSource.IsUrl"/> for this site.
    /// </summary>
    private async Task<(Dictionary<string, decimal> ByUrl, int Fetched)> MoldCapacitiesAsync(
        List<Card> molds, Func<string, bool> isNew, ISet<string> noExtraInfo, int budget, CancellationToken ct)
    {
        var need = molds
            .Where(m => NeedsPage(m) && isNew(m.Url) && !noExtraInfo.Contains(m.Url))
            .Take(budget).ToList();
        var found = new Dictionary<string, decimal>();
        using var gate = new SemaphoreSlim(PageParallelism);
        await Task.WhenAll(need.Select(async mold =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var text = Description(await GetAsync(mold.Url, ct));
                if (Capacity(text) is { } capacity) lock (found) found[mold.Url] = capacity;
                else lock (found) noExtraInfo.Add(mold.Url);
            }
            // One page timing out or failing to parse must not fail the whole site; only the read's own cancellation does.
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                lock (found) noExtraInfo.Add(mold.Url);
            }
            finally { gate.Release(); }
        }));
        return (found, need.Count);
    }

    private async Task<string> GetAsync(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"{url} answered {(int)response.StatusCode}.");
        return await response.Content.ReadAsStringAsync(ct);
    }

    // ---- Listing ------------------------------------------------------------------------------------------------------

    /// <summary>The product cards of a category page: id, name, url, image and variants (label, price).</summary>
    public static IReadOnlyList<Card> ParseListing(string html)
    {
        var items = new List<Card>();
        var seen = new HashSet<int>();
        foreach (var raw in html.Split("class=\"preview fn_product\"").Skip(1))
        {
            var card = raw.Split("<!-- Я ТУТ БУВ -->")[0];
            var m = ProductName().Match(card);
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out var id) || !seen.Add(id)) continue;
            var image = Image().Match(card);
            var variants = new List<(string, decimal)>();
            var starts = VariantStart().Matches(card).Select(x => x.Index).ToList();
            for (var i = 0; i < starts.Count; i++)
            {
                var part = card[starts[i]..(i + 1 < starts.Count ? starts[i + 1] : card.Length)];
                var price = Price().Match(part);
                if (!price.Success || !decimal.TryParse(price.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) continue;
                var label = Label().Match(part);
                variants.Add((label.Success ? WebUtility.HtmlDecode(label.Groups[1].Value) : "", value));
            }
            items.Add(new Card(id, WebUtility.HtmlDecode(m.Groups[3].Value).Trim(), BaseUrl + m.Groups[2].Value.TrimStart('/'),
                image.Success ? image.Groups[1].Value : null, variants));
        }
        return items;
    }

    [GeneratedRegex(@"class=""product_name"" data-product=""(\d+)"" href=""([^""]+)"">([^<]+)</a>", RegexOptions.None, 1000)]
    private static partial Regex ProductName();

    [GeneratedRegex(@"<img[^>]*src=""([^""]+)""", RegexOptions.None, 1000)]
    private static partial Regex Image();

    [GeneratedRegex(@"<input id=""variant_", RegexOptions.None, 1000)]
    private static partial Regex VariantStart();

    [GeneratedRegex(@"data-price=""([\d.]+)""", RegexOptions.None, 1000)]
    private static partial Regex Price();

    [GeneratedRegex(@"var_label_title"">\s*([^<]*?)\s*</div>", RegexOptions.None, 1000)]
    private static partial Regex Label();

    // ---- Product page, sizes, names -------------------------------------------------------------------------------------

    /// <summary>The text of a product page from «Опис» on, without the sections that follow it.</summary>
    public static string Description(string html)
    {
        html = ScriptOrStyle().Replace(html, "");
        var text = Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ");
        var start = text.IndexOf(" Опис ", StringComparison.Ordinal);
        if (start < 0) return "";
        text = text[start..];
        foreach (var stop in new[] { "Написати відгук", "Похожие товары", "Схожі товари", "Рекомендовані товари" })
        {
            var end = text.IndexOf(stop, StringComparison.Ordinal);
            if (end > 0) text = text[..end];
        }
        return text;
    }

    [GeneratedRegex(@"<script.*?</script>|<style.*?</style>", RegexOptions.Singleline, 1000)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex("<[^>]+>", RegexOptions.None, 1000)]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+", RegexOptions.None, 1000)]
    private static partial Regex Spaces();

    private const string Num = @"(\d+(?:[.,]\d+)?)(?:\s*[-–]\s*(\d+(?:[.,]\d+)?))?\s*(?:г|гр|грам\w*|мл)(?![а-яіїє])";

    [GeneratedRegex(@"[Вв]ага (?:[а-яії]+ )?(?:мила|виробу|бруска|шматочка)\D{0,25}?" + Num, RegexOptions.None, 1000)]
    private static partial Regex CapacityWeight();

    [GeneratedRegex(@"(?:об.єм|вагою)\w*\D{0,25}?" + Num, RegexOptions.None, 1000)]
    private static partial Regex CapacityVolume();

    [GeneratedRegex(@"[Мм]аса (?:мила|виробу)\D{0,20}?" + Num, RegexOptions.None, 1000)]
    private static partial Regex CapacityMass();

    [GeneratedRegex(@"(?:форм\w* )?на " + Num, RegexOptions.None, 1000)]
    private static partial Regex CapacityFor();

    /// <summary>Soap weight a mold holds, from its description; the upper bound of a range («30-35г»). Null when none is named.</summary>
    public static decimal? Capacity(string text)
    {
        foreach (var pattern in new[] { CapacityWeight(), CapacityVolume(), CapacityMass(), CapacityFor() })
            foreach (Match m in pattern.Matches(text))
            {
                var number = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value;
                if (decimal.TryParse(number.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v > 0) return v;
            }
        return null;
    }

    /// <summary>The size in a variant label or a name: «10мл», «1 кг» (1000 г), «1 літр» (1000 мл), or the pieces of «6шт на пластині».</summary>
    public static SizeInfo Size(string text)
    {
        var t = text.ToLowerInvariant().Replace(',', '.');
        if (SizeAmount().Match(t) is { Success: true } m
            && decimal.TryParse(m.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n))
        {
            var unit = m.Groups[2].Value;
            if (unit == "кг") return new(n * 1000, "g", 1);
            if (unit.StartsWith('л')) return new(n * 1000, "ml", 1);
            return new(n, unit == "мл" ? "ml" : "g", 1);
        }
        if (SizePieces().Match(t) is { Success: true } p && int.TryParse(p.Groups[1].Value, out var pieces)) return new(null, null, pieces);
        return new(null, null, 1);
    }

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*(мл|л|літр\w*|кг|г|гр)(?![а-яіїє])", RegexOptions.None, 1000)]
    private static partial Regex SizeAmount();

    [GeneratedRegex(@"(\d+)\s*шт", RegexOptions.None, 1000)]
    private static partial Regex SizePieces();

    /// <summary>The product name without the site's trailing «...» and «запашка (ароматизатор)».</summary>
    public static string Clean(string name)
    {
        name = TrailingDots().Replace(name, "");
        name = TrailingFragrance().Replace(name, "");
        return Spaces().Replace(name, " ").Trim();
    }

    [GeneratedRegex(@"[\s,]*\.\.\.$", RegexOptions.None, 1000)]
    private static partial Regex TrailingDots();

    [GeneratedRegex(@"\s+запашка \(ароматизатор\)$", RegexOptions.None, 1000)]
    private static partial Regex TrailingFragrance();

    // ---- Products ---------------------------------------------------------------------------------------------------

    /// <summary>A product of a category other than molds in the app's terms, or null when it is not one (a cream, a set, no price, no size).</summary>
    public static SiteProduct? Convert(CategoryKey category, Card card) => category switch
    {
        CategoryKey.SoapBase => SoapBase(card),
        CategoryKey.Pigment => Pigment(card),
        CategoryKey.Fragrance => Fragrance(card),
        CategoryKey.Extract => Extract(card),
        _ => null,
    };

    /// <summary>Whether the weight of a mold is not in its name, so its product page has to be read (stamps and tools have none).</summary>
    public static bool NeedsPage(Card card) => Size(card.Name).Amount is null && !NoCapacityName().IsMatch(card.Name);

    [GeneratedRegex("штамп|^молд|лопатк", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex NoCapacityName();

    /// <summary>
    /// A mold has one pack, «1 шт», priced per piece from its smallest set (so the seeded packs keep matching). A mold without a
    /// weight is not a catalog mold: it is dropped when new, and kept (the weight is not needed) when the app already has it.
    /// </summary>
    public static SiteProduct? Mold(Card card, decimal? capacity, bool isNew)
    {
        var (pieces, price) = card.Variants.Select(v => (Pieces: Size(v.Label).Pieces, v.Price)).MinBy(s => s.Pieces); // the single piece when there is one
        capacity ??= Size(card.Name).Amount;
        if (isNew && capacity is not > 0) return null;
        return Build(card, CategoryKey.Mold, MeasureUnit.Piece, 1, capacity, Categories.DefaultMoldUses, 1, [(1, Money(price / pieces))]);
    }

    private static SiteProduct? SoapBase(Card card)
    {
        if (CreamOrLotion().IsMatch(card.Name)) return null;
        var variants = Sized(card);
        if (variants.Count == 0) return null;
        var kilo = variants.Where(v => v.Amount == 1000).ToList();
        var chosen = kilo.Count > 0 ? kilo[0] : variants.MaxBy(Order)!;
        return FromVariants(card, CategoryKey.SoapBase, MeasureUnit.Gram, 100, chosen, variants);
    }

    [GeneratedRegex("крем|lotion|шампун", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex CreamOrLotion();

    private static SiteProduct? Pigment(Card card)
    {
        if (Set().IsMatch(card.Name)) return null;
        var variants = Sized(card);
        if (variants.Count == 0) return null;
        var chosen = variants.MinBy(Order)!;
        // Liquid colours sold by weight count as millilitres: 1 г ≈ 1 мл.
        return chosen.Unit == "ml" || Liquid().IsMatch(card.Name)
            ? FromVariants(card, CategoryKey.Pigment, MeasureUnit.Drop, 3, chosen, variants)
            : FromVariants(card, CategoryKey.Pigment, MeasureUnit.Gram, 1, chosen, variants);
    }

    [GeneratedRegex("набір", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Set();

    [GeneratedRegex("рідк", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Liquid();

    private static SiteProduct? Fragrance(Card card)
    {
        if (FoodOrStabilizer().IsMatch(card.Name)) return null;
        var variants = Sized(card).Where(v => v.Unit == "ml").ToList();
        if (variants.Count == 0) return null;
        return FromVariants(card, CategoryKey.Fragrance, MeasureUnit.Drop, 15, variants.MinBy(Order)!, variants);
    }

    [GeneratedRegex("харчовий|стабілізатор|блотер", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex FoodOrStabilizer();

    private static SiteProduct? Extract(Card card)
    {
        var variants = Sized(card);
        if (variants.Count == 0) return null;
        var chosen = variants.MinBy(Order)!;
        // Extracts are in ml (1 г ≈ 1 мл): a CO2 extract is dosed by the drop, so its portion is 0.15 мл (3 drops); a glycolic one 3 мл.
        return Co2().IsMatch(card.Name)
            ? FromVariants(card, CategoryKey.Extract, MeasureUnit.Milliliter, 0.15m, chosen, variants)
            : FromVariants(card, CategoryKey.Extract, MeasureUnit.Milliliter, 3, chosen, variants);
    }

    [GeneratedRegex("CO2", RegexOptions.None, 1000)]
    private static partial Regex Co2();

    private sealed record Variant(decimal Amount, string Unit, decimal Price);

    /// <summary>The variants with a known size (a variant without a label takes the size from the name).</summary>
    private static List<Variant> Sized(Card card) => [.. card.Variants
        .Select(v => (Size: Size(v.Label.Length > 0 ? v.Label : card.Name), v.Price))
        .Where(v => v.Size is { Amount: > 0, Unit: not null })
        .Select(v => new Variant(v.Size.Amount!.Value, v.Size.Unit!, v.Price))];

    /// <summary>The order the scraper picked by: size, then unit, then price.</summary>
    private static (decimal, string, decimal) Order(Variant v) => (v.Amount, v.Unit, v.Price);

    private static SiteProduct? FromVariants(Card card, CategoryKey category, MeasureUnit unit, decimal typical, Variant chosen, List<Variant> variants) =>
        // One pack per quantity (the cheapest), all in the chosen one's unit family.
        Build(card, category, unit, typical, null, 1, chosen.Amount,
            variants.Where(v => v.Unit == chosen.Unit).GroupBy(v => v.Amount).Select(g => (g.Key, Money(g.Min(v => v.Price)))));

    /// <summary>Null when the chosen size has no price (a product the app cannot buy).</summary>
    private static SiteProduct? Build(Card card, CategoryKey category, MeasureUnit unit, decimal typical, decimal? capacity, int uses,
        decimal chosenQuantity, IEnumerable<(decimal Quantity, decimal Price)> packs)
    {
        var list = packs.Where(p => p.Price > 0).OrderBy(p => p.Quantity).Select(p => new SitePack(p.Quantity, p.Price)).ToList();
        return list.Any(p => p.Quantity == chosenQuantity)
            ? new SiteProduct(card.Url, category, Clean(card.Name), unit, typical, capacity, uses, card.Image, list, chosenQuantity)
            : null;
    }

    private static decimal Money(decimal price) => Math.Round(price, 2, MidpointRounding.ToEven);
}
