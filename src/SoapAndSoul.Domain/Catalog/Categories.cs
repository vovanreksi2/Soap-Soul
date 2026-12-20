using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Domain.Catalog.MeasureUnit;

namespace SoapAndSoul.Domain.Catalog;

/// <summary>The cosmetic lines and the fixed set of ingredient categories of each, in display order.</summary>
public static class Categories
{
    public const int DefaultMoldUses = 100;

    private static readonly IReadOnlyList<CategoryDefinition> Soap =
    [
        new(CategoryKey.Mold, CosmeticLine.Soap, "Форма", "ph-shapes", [Piece], Required: true,
            "Одна форма. Основа й вага рецепта підлаштуються під її об’єм.", ArtRole.Vessel, "Форма на місці", Single: true, HasCapacity: true, Amortized: true)
        {
            TagFilters = [TagFilter.Material, TagFilter.Size],
        },
        new(CategoryKey.SoapBase, CosmeticLine.Soap, "Основа", "ph-cube", [Gram], Required: true,
            "Кількість = об’єм обраної форми.", ArtRole.Fill, "Основу залито", Single: true),
        new(CategoryKey.Pigment, CosmeticLine.Soap, "Барвник", "ph-palette", [Drop, Milliliter, Gram], Required: true,
            "Можна кілька відтінків.", ArtRole.Tint, "Додано барвник")
        {
            TagFilters = [TagFilter.Color],
        },
        new(CategoryKey.Extract, CosmeticLine.Soap, "Екстракт", "ph-test-tube", [Milliliter, Gram], Required: false,
            "Можна кілька.", ArtRole.Inclusion, "Додано екстракт"),
        new(CategoryKey.Fragrance, CosmeticLine.Soap, "Запашка", "ph-drop", [Drop, Milliliter], Required: false,
            "Можна кілька. Не поєднуються з ефірними оліями.", ArtRole.Scent, "Додано запашку")
        {
            ExclusiveWith = CategoryKey.EssentialOil,
        },
        new(CategoryKey.EssentialOil, CosmeticLine.Soap, "Ефірна олія", "ph-leaf", [Drop, Milliliter], Required: false,
            "Не поєднуються із запашками — вибір прибере їх.", ArtRole.Scent, "Додано ефірну олію")
        {
            ExclusiveWith = CategoryKey.Fragrance,
        },
        new(CategoryKey.AdditionalMaterials, CosmeticLine.Soap, "Додаткові матеріали", "ph-puzzle-piece", [Piece], Required: false,
            "Люфа… Можна кілька.", ArtRole.None, "Додаткові матеріали на місці"),
        new(CategoryKey.Packaging, CosmeticLine.Soap, "Пакування", "ph-package", [Piece], Required: true,
            "Коробка, етикетка, стрічка…", ArtRole.Wrap, "Пакування готове"),
        Consumables(CosmeticLine.Soap),
    ];

    private static readonly IReadOnlyList<CategoryDefinition> Perfume =
    [
        new(CategoryKey.Bottle, CosmeticLine.Perfume, "Флакон", "ph-flask", [Piece], Required: true,
            "Один флакон. Основа підлаштується під його об’єм.", ArtRole.Vessel, "Флакон на місці", Single: true, HasCapacity: true),
        new(CategoryKey.PerfumeBase, CosmeticLine.Perfume, "Основа", "ph-drop-half", [Milliliter], Required: true,
            "Кількість = об’єм обраного флакона.", ArtRole.Fill, "Основу налито", Single: true),
        new(CategoryKey.Fragrance, CosmeticLine.Perfume, "Запашка", "ph-drop", [Drop, Milliliter], Required: true,
            "Можна кілька.", ArtRole.Scent, "Додано запашку"),
        Consumables(CosmeticLine.Perfume),
    ];

    private static readonly IReadOnlyList<CategoryDefinition> Candle =
    [
        new(CategoryKey.Container, CosmeticLine.Candle, "Ємність", "ph-cylinder", [Piece], Required: false,
            "Одна ємність. Віск і вага свічки підлаштуються під її об’єм. Не поєднується з формою.", ArtRole.Vessel, "Ємність на місці", Single: true, HasCapacity: true)
        {
            ExclusiveWith = CategoryKey.CandleMold,
        },
        new(CategoryKey.CandleMold, CosmeticLine.Candle, "Форма", "ph-shapes", [Piece], Required: false,
            "Одна форма. Віск і вага свічки підлаштуються під її об’єм. Не поєднується з ємністю.", ArtRole.Vessel, "Форма на місці", Single: true, HasCapacity: true, Amortized: true)
        {
            ExclusiveWith = CategoryKey.Container,
        },
        new(CategoryKey.Wick, CosmeticLine.Candle, "Ґніт", "ph-line-vertical", [Piece], Required: true,
            "Ґніт із тримачем; на широку ємність — два.", ArtRole.Wick, "Ґніт закріплено"),
        new(CategoryKey.Wax, CosmeticLine.Candle, "Віск", "ph-drop-half-bottom", [Gram], Required: true,
            "Кількість = об’єм обраної ємності або форми.", ArtRole.Fill, "Віск залито", Single: true, AmountByHand: true),
        new(CategoryKey.Dye, CosmeticLine.Candle, "Барвник", "ph-palette", [Gram], Required: false,
            "Можна кілька відтінків.", ArtRole.Tint, "Віск забарвлено", AmountByHand: true)
        {
            TagFilters = [TagFilter.Color],
        },
        new(CategoryKey.CandleFragrance, CosmeticLine.Candle, "Запашка", "ph-drop", [Gram], Required: true,
            "Зазвичай 6–10 % від ваги воску.", ArtRole.Scent, "Додано запашку", AmountByHand: true),
        new(CategoryKey.Decor, CosmeticLine.Candle, "Декор", "ph-flower-lotus", [Gram, Piece], Required: false,
            "Сухоцвіти, блискітки на поверхні.", ArtRole.Decor, "Декор на поверхні", AmountByHand: true),
        new(CategoryKey.Packaging, CosmeticLine.Candle, "Пакування", "ph-package", [Piece], Required: true,
            "Кришка, етикетка, коробка…", ArtRole.Wrap, "Пакування готове"),
        Consumables(CosmeticLine.Candle),
    ];

    /// <summary>
    /// The one «Витратні матеріали» category every line lists last (gloves, a mask, a syringe): optional, counted in pieces or
    /// pairs, and amounted per batch, not per piece. The same definition for each line, so a shared key stays identical.
    /// </summary>
    private static CategoryDefinition Consumables(CosmeticLine line) =>
        new(CategoryKey.Tools, line, "Витратні матеріали", "ph-hand-grabbing", [Piece, Pair], Required: false,
            "Рукавички, маска, шприц… Кількість — на партію.", ArtRole.None, "Витратні матеріали напоготові", PerBatch: true);

    /// <summary>Every line, in display order. Adding a line means one more entry here and one more <see cref="CosmeticLine"/>.</summary>
    public static readonly IReadOnlyList<LineDefinition> Lines =
    [
        new(CosmeticLine.Candle, "candle", "Свічки", "ph-fire", CategoryKey.Wax, Gram, "Вага свічки (г)", "Вага", "ph-scales",
            new("Виготовити", "Виготовлення", "Виготовляли", "Партію виготовлено", "Свічка готова", "ph-flame"), ArtShape.Jar, 70, Candle)
        {
            OneOf = [[CategoryKey.Container, CategoryKey.CandleMold]],
        },
        new(CosmeticLine.Soap, "soap", "Мило", "ph-hand-soap", CategoryKey.SoapBase, Gram, "Вага мила (г)", "Вага", "ph-scales",
            new("Зварити", "Варіння", "Варили", "Партію зварено", "Мило готове", "ph-cooking-pot"), ArtShape.Mold, 200, Soap)
        {
            OneOf = [[CategoryKey.Fragrance, CategoryKey.EssentialOil]],
        },
        new(CosmeticLine.Perfume, "perfume", "Парфуми", "ph-sparkle", CategoryKey.PerfumeBase, Milliliter, "Об’єм флакона (мл)", "Об’єм", "ph-flask",
            new("Змішати", "Змішування", "Змішували", "Партію змішано", "Парфуми готові", "ph-eyedropper"), ArtShape.Bottle, 330, Perfume),
    ];

    public static LineDefinition Line(CosmeticLine line) =>
        Lines.FirstOrDefault(l => l.Line == line) ?? throw new ArgumentOutOfRangeException(nameof(line), line, null);

    public static IReadOnlyList<CategoryDefinition> For(CosmeticLine line) => Line(line).Categories;

    public static CategoryDefinition? Find(CosmeticLine line, CategoryKey key) =>
        For(line).FirstOrDefault(c => c.Key == key);

    /// <summary>
    /// The category by its key, whatever the line (null for a key no line defines). A key shared by several lines has the
    /// same label, icon, units and flags in each (a domain test keeps them equal); only the hint and the rules of the line differ.
    /// </summary>
    public static CategoryDefinition? Definition(CategoryKey key) =>
        Lines.SelectMany(l => l.Categories).FirstOrDefault(c => c.Key == key);

    /// <summary>The lines an ingredient of this category can be used in, in display order (empty for an undefined key).</summary>
    public static IReadOnlyList<CosmeticLine> LinesOf(CategoryKey key) =>
        [.. Lines.Where(l => l.Categories.Any(c => c.Key == key)).Select(l => l.Line)];

    public static CategoryDefinition Get(CosmeticLine line, CategoryKey key) =>
        Find(line, key) ?? throw new ArgumentException($"Category {key} does not exist in line {line}.", nameof(key));

    public static CategoryKey BaseOf(CosmeticLine line) => Line(line).Base;

    /// <summary>Unit of the recipe weight and of mold/bottle capacity.</summary>
    public static MeasureUnit CapacityUnit(CosmeticLine line) => Line(line).CapacityUnit;

    /// <summary>Categories that cannot be combined with <paramref name="key"/> in one recipe.</summary>
    public static CategoryKey? ExclusiveWith(CosmeticLine line, CategoryKey key) => Find(line, key)?.ExclusiveWith;

    /// <summary>The «one of» group a category of the line belongs to (<see cref="LineDefinition.OneOf"/>), or null.</summary>
    public static IReadOnlyList<CategoryKey>? GroupOf(CosmeticLine line, CategoryKey key) =>
        Line(line).OneOf.FirstOrDefault(g => g.Contains(key));

    /// <summary>
    /// What a recipe of the line needs, in line order: each required category, and each «one of» group at the place of its
    /// first member (its categories in line order).
    /// </summary>
    public static IReadOnlyList<Requirement> Requirements(CosmeticLine line)
    {
        var categories = For(line);
        var result = new List<Requirement>();
        foreach (var category in categories)
        {
            if (category.Required) result.Add(new([category]));
            else if (GroupOf(line, category.Key) is { } group)
            {
                var members = categories.Where(c => group.Contains(c.Key)).ToList();
                if (members[0] == category) result.Add(new(members));
            }
        }
        return result;
    }

    /// <summary>
    /// What the recipe still needs, in slot order («Не обрано: …», <see cref="SoapAndSoul.Domain.Text.Formatting.NotChosen"/>): each required
    /// category it has nothing in, and each «one of» group none of whose categories it has.
    /// </summary>
    /// <param name="lookup">Resolves the recipe's ingredients; unknown ones count as nothing.</param>
    public static IReadOnlyList<Requirement> MissingRequired(RecipeDto recipe, Func<Guid, IngredientDto?> lookup)
    {
        var filled = Filled(recipe, lookup).ToHashSet();
        return [.. Requirements(recipe.Line).Where(r => !r.Categories.Any(c => filled.Contains(c.Key)))];
    }

    /// <summary>
    /// The recipe screen's slots in order: first, in line order, the required categories and the members of the «one of»
    /// groups, except an empty member of a group another member fills; then the other categories that hold something, in the
    /// order their first item was added (so a new one goes to the end); then the empty ones in line order. A second item of a
    /// category stays in its category's slot. A group's member keeps its place when it is filled, as a required slot does.
    /// </summary>
    /// <param name="lookup">Resolves the recipe's ingredients; unknown ones count as nothing.</param>
    public static IReadOnlyList<CategorySlot> SlotOrder(RecipeDto recipe, Func<Guid, IngredientDto?> lookup)
    {
        var categories = For(recipe.Line);
        var added = Filled(recipe, lookup).Distinct().ToList();
        bool Needed(CategoryDefinition c) => c.Required || GroupOf(recipe.Line, c.Key) is { } g && !g.Any(added.Contains);
        bool InPlace(CategoryDefinition c) => Needed(c) || GroupOf(recipe.Line, c.Key) is not null && added.Contains(c.Key);
        IEnumerable<CategoryDefinition> ordered =
        [
            .. categories.Where(InPlace),
            .. added.Select(key => categories.FirstOrDefault(c => c.Key == key)).OfType<CategoryDefinition>().Where(c => !InPlace(c)),
            .. categories.Where(c => !InPlace(c) && !added.Contains(c.Key)),
        ];
        return [.. ordered.Select(c => new CategorySlot(c, Needed(c)))];
    }

    /// <summary>The categories of the recipe's items, in item order (unknown ingredients count as nothing).</summary>
    private static IEnumerable<CategoryKey> Filled(RecipeDto recipe, Func<Guid, IngredientDto?> lookup) =>
        recipe.Items.Select(i => lookup(i.IngredientId)?.Category).OfType<CategoryKey>();

    public static string LineIcon(CosmeticLine line) => Line(line).Icon;

    public static string LineLabel(CosmeticLine line) => Line(line).Label;
}
