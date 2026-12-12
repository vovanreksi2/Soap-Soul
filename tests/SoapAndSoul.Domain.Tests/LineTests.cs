using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class LineTests
{
    [Fact]
    public void When_lines_are_defined_Then_each_has_one_definition_with_its_own_slug()
    {
        Assert.Equal(Enum.GetValues<CosmeticLine>().Order(), Categories.Lines.Select(l => l.Line).Order());
        Assert.Equal(Categories.Lines.Count, Categories.Lines.Select(l => l.Slug).Distinct().Count());
        Assert.All(Categories.Lines, l => Assert.Contains(l.Categories, c => c.Key == l.Base));
        Assert.All(Categories.Lines, l => Assert.All(l.Categories, c => Assert.Equal(l.Line, c.Line)));
    }

    [Fact]
    public void When_line_words_are_read_Then_soap_is_boiled_and_perfume_is_mixed()
    {
        Assert.Equal(new LineWords("Зварити", "Варіння", "Варили", "Партію зварено", "Мило готове", "ph-cooking-pot"), Categories.Line(CosmeticLine.Soap).Words);
        Assert.Equal(new LineWords("Змішати", "Змішування", "Змішували", "Партію змішано", "Парфуми готові", "ph-eyedropper"), Categories.Line(CosmeticLine.Perfume).Words);
    }

    [Fact]
    public void When_line_words_are_read_Then_a_candle_is_made()
    {
        Assert.Equal(new LineWords("Виготовити", "Виготовлення", "Виготовляли", "Партію виготовлено", "Свічка готова", "ph-flame"), Categories.Line(CosmeticLine.Candle).Words);
        Assert.Equal(("candle", "Свічки", "ph-fire", CategoryKey.Wax, MeasureUnit.Gram, "Вага свічки (г)", ArtShape.Jar),
            (Categories.Line(CosmeticLine.Candle).Slug, Categories.Line(CosmeticLine.Candle).Label, Categories.Line(CosmeticLine.Candle).Icon,
                Categories.Line(CosmeticLine.Candle).Base, Categories.Line(CosmeticLine.Candle).CapacityUnit,
                Categories.Line(CosmeticLine.Candle).CapacityLabel, Categories.Line(CosmeticLine.Candle).Shape));
    }

    [Fact]
    public void When_lines_are_listed_Then_candles_come_first_then_soap_then_perfume()
    {
        Assert.Equal([CosmeticLine.Candle, CosmeticLine.Soap, CosmeticLine.Perfume], Categories.Lines.Select(l => l.Line));
        Assert.Equal(
            [CategoryKey.Container, CategoryKey.Wick, CategoryKey.Wax, CategoryKey.Dye, CategoryKey.Fragrance, CategoryKey.Decor, CategoryKey.Packaging],
            Categories.For(CosmeticLine.Candle).Select(c => c.Key));
    }

    [Fact]
    public void When_line_hues_are_read_Then_candles_are_yellow_soap_is_blue_and_perfume_is_pink()
    {
        Assert.Equal(70, Categories.Line(CosmeticLine.Candle).Hue);
        Assert.Equal(200, Categories.Line(CosmeticLine.Soap).Hue);
        Assert.Equal(330, Categories.Line(CosmeticLine.Perfume).Hue);
    }

    [Fact]
    public void When_line_hues_are_compared_Then_each_is_at_least_60_degrees_from_every_other()
    {
        var hues = Categories.Lines.Select(l => l.Hue).ToList();
        Assert.All(hues, h => Assert.InRange(h, 0, 359));
        foreach (var a in hues)
            foreach (var b in hues.Where(other => other != a))
            {
                var apart = Math.Min(Math.Abs(a - b), 360 - Math.Abs(a - b));
                Assert.True(apart >= 60, $"Hues {a} and {b} are only {apart} degrees apart.");
            }
        Assert.Equal(hues.Count, hues.Distinct().Count());
    }

    [Fact]
    public void When_the_line_is_unknown_Then_it_throws_instead_of_falling_back() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Categories.Line((CosmeticLine)99));

    [Fact]
    public void When_required_slots_are_empty_Then_they_are_listed_in_order()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece);
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Drop);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 0, 1, null,
            [new(mold.Id, 1), new(fragrance.Id, 5), new(Guid.NewGuid(), 1)]); // the last one is unknown

        var missing = Categories.MissingRequired(recipe, Lookup(mold, fragrance));

        Assert.Equal([CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Extract, CategoryKey.Packaging], missing.Select(c => c.Key));
    }

    [Theory]
    [InlineData(CosmeticLine.Soap)]
    [InlineData(CosmeticLine.Perfume)]
    [InlineData(CosmeticLine.Candle)]
    public void When_a_recipe_has_every_required_category_Then_nothing_is_missing(CosmeticLine line)
    {
        var items = Categories.For(line).Where(c => c.Required)
            .Select(c => Ing(c.Key, c.DefaultUnit, line: line)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), line, "Рецепт", "", 30, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        Assert.Empty(Categories.MissingRequired(recipe, Lookup(items)));
    }

    [Fact]
    public void When_a_candle_has_nothing_Then_the_required_slots_are_listed_in_order()
    {
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Candle, "Свічка", "", 100, 0, 1, null, []);

        var missing = Categories.MissingRequired(recipe, Lookup());

        Assert.Equal([CategoryKey.Container, CategoryKey.Wick, CategoryKey.Wax, CategoryKey.Fragrance, CategoryKey.Packaging], missing.Select(c => c.Key));
    }

    [Fact]
    public void When_a_perfume_is_full_Then_nothing_is_missing()
    {
        var items = Categories.For(CosmeticLine.Perfume).Where(c => c.Required)
            .Select(c => Ing(c.Key, c.DefaultUnit, line: CosmeticLine.Perfume)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Perfume, "Парфум", "", 30, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        Assert.Empty(Categories.MissingRequired(recipe, Lookup(items)));
    }

    [Theory]
    [InlineData(CosmeticLine.Soap, new CategoryKey[0],
        new[] { CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Extract, CategoryKey.Packaging, CategoryKey.Fragrance, CategoryKey.EssentialOil, CategoryKey.Tools })]
    [InlineData(CosmeticLine.Soap, new[] { CategoryKey.Mold, CategoryKey.Fragrance, CategoryKey.SoapBase, CategoryKey.Packaging },
        new[] { CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Extract, CategoryKey.Packaging, CategoryKey.Fragrance, CategoryKey.EssentialOil, CategoryKey.Tools })]
    [InlineData(CosmeticLine.Soap, new[] { CategoryKey.Tools, CategoryKey.Pigment, CategoryKey.EssentialOil, CategoryKey.Tools },
        new[] { CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Extract, CategoryKey.Packaging, CategoryKey.Tools, CategoryKey.EssentialOil, CategoryKey.Fragrance })]
    [InlineData(CosmeticLine.Perfume, new[] { CategoryKey.Fragrance, CategoryKey.Bottle },
        new[] { CategoryKey.Bottle, CategoryKey.PerfumeBase, CategoryKey.Fragrance })]
    [InlineData(CosmeticLine.Candle, new[] { CategoryKey.Container, CategoryKey.Decor, CategoryKey.Wax, CategoryKey.Dye, CategoryKey.Decor },
        new[] { CategoryKey.Container, CategoryKey.Wick, CategoryKey.Wax, CategoryKey.Fragrance, CategoryKey.Packaging, CategoryKey.Decor, CategoryKey.Dye })]
    public void When_slots_are_ordered_Then_required_come_first_and_optional_ones_follow_in_the_order_they_were_added(
        CosmeticLine line, CategoryKey[] added, CategoryKey[] expected)
    {
        var items = added.Select(key => Ing(key, MeasureUnit.Piece, line: line)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), line, "Рецепт", "", 100, 0, 1, null,
            [new(Guid.NewGuid(), 1), .. items.Select(i => new RecipeItemDto(i.Id, 1))]); // the first one is unknown

        Assert.Equal(expected, Categories.SlotOrder(recipe, Lookup(items)).Select(c => c.Key));
    }
}
