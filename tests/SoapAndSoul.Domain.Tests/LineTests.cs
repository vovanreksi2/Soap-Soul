using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class LineTests
{
    [Fact]
    public void Every_line_has_one_definition_with_its_own_slug()
    {
        Assert.Equal(Enum.GetValues<CosmeticLine>(), Categories.Lines.Select(l => l.Line));
        Assert.Equal(Categories.Lines.Count, Categories.Lines.Select(l => l.Slug).Distinct().Count());
        Assert.All(Categories.Lines, l => Assert.Contains(l.Categories, c => c.Key == l.Base));
        Assert.All(Categories.Lines, l => Assert.All(l.Categories, c => Assert.Equal(l.Line, c.Line)));
    }

    [Fact]
    public void Soap_is_boiled_and_perfume_is_mixed()
    {
        Assert.Equal(new LineWords("Зварити", "Варіння", "Варили", "Партію зварено"), Categories.Line(CosmeticLine.Soap).Words);
        Assert.Equal(new LineWords("Змішати", "Змішування", "Змішували", "Партію змішано"), Categories.Line(CosmeticLine.Perfume).Words);
    }

    [Fact]
    public void Unknown_line_throws_instead_of_falling_back() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Categories.Line((CosmeticLine)99));

    [Fact]
    public void Missing_required_lists_the_empty_required_slots_in_order()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece);
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Drop);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 0, 1, null,
            [new(mold.Id, 1), new(fragrance.Id, 5), new(Guid.NewGuid(), 1)]); // the last one is unknown

        var missing = Categories.MissingRequired(recipe, Lookup(mold, fragrance));

        Assert.Equal([CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Extract, CategoryKey.Packaging], missing.Select(c => c.Key));
    }

    [Fact]
    public void Nothing_is_missing_from_a_full_perfume()
    {
        var items = Categories.For(CosmeticLine.Perfume).Where(c => c.Required)
            .Select(c => Ing(c.Key, c.DefaultUnit, line: CosmeticLine.Perfume)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Perfume, "Парфум", "", 30, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        Assert.Empty(Categories.MissingRequired(recipe, Lookup(items)));
    }
}
