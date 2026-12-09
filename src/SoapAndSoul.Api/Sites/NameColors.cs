using System.Text.RegularExpressions;
using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Api.Sites;

/// <summary>
/// The colour of an ingredient on the brewing picture, guessed from its name (a palette colour, or null for «Без кольору»).
/// Only categories whose art role uses a colour have rules. The rules are Ukrainian and English stems matched at the start of
/// a word, the first rule that matches wins, so the specific ones come first. Not tied to a site.
/// </summary>
public static class NameColors
{
    private sealed record Rule(Regex Stems, string? Color);

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly IReadOnlyDictionary<CategoryKey, Rule[]> Rules = new Dictionary<CategoryKey, Rule[]>
    {
        [CategoryKey.Pigment] = Build(
            ("чорн|black|dark gray", null), // not in the palette: stops the pearl rule below from tinting it cream
            ("біло-бузк", "Бузковий"), ("біло-блакит", "Синій"),
            ("помаранчево-червон|orange-red", "Червоний"),
            ("помаранч|мандарин|orange|salmon|мідн|copper|нюд|nude|персик", "Персиковий"),
            ("коричн|brown|какао|кав\\b|coffee|шоколад|коньяк|cognac", "Коричневий"),
            ("золот|gold|бронз|bronze|карамел|caramel", "Золотий"),
            ("рож|pink|rose|троянд|малинов", "Рожевий"),
            ("червон|red\\b|бордов|vine|винно", "Червоний"),
            ("light purple|бузк|лаванд|lilac", "Бузковий"),
            ("фіолет|violet|purple", "Фіолетовий"),
            ("синь|синій|синя|блакит|бірюз|blue|aqua|navy|океан|небо|ультрамарин", "Синій"),
            ("зелен|green|олив|olive|салат|смарагд|лайм|хвоя", "Зелений"),
            ("жовт|yellow|лимон|lemon|медов", "Медовий"),
            ("біл|white|титан", "Білий"),
            ("крем|cream|перламутр|перлин", "Кремовий")),
        [CategoryKey.SoapBase] = Build(
            ("чорн|black|вугіл|coal|калійна паста", null),
            ("грязь|mud", "Коричневий"), ("вершк|крем", "Кремовий"), ("медов|honey", "Медовий"),
            ("олив", "Зелений"), ("біл|white", "Білий")),
        [CategoryKey.Extract] = Build(
            ("лаванд", "Бузковий"), ("виноград", "Фіолетовий"), ("грейпфрут|апельсин", "Персиковий"),
            ("ромашк|календул|обліпих", "Медовий"), ("мигдальн", "Кремовий"),
            ("алое|кропив|чайне дерево|огірк|ламінар|петрушк|розмарин|шавлі|гінкго|горіха", "Зелений")),
    };

    /// <summary>The palette hex (upper case) for a product name, or null.</summary>
    public static string? For(CategoryKey category, string name)
    {
        if (!Rules.TryGetValue(category, out var rules)) return null;
        foreach (var rule in rules)
            if (rule.Stems.IsMatch(name))
                return rule.Color is null ? null : Palette.Colors.Single(c => c.Name == rule.Color).Hex;
        return null;
    }

    private static Rule[] Build(params (string Stems, string? Color)[] rules) =>
        [.. rules.Select(r => new Rule(
            new Regex(@"(?<!\w)(?:" + r.Stems + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout), r.Color))];
}
