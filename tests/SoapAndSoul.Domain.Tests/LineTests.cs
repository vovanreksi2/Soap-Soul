using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class LineTests
{
    [Fact]
    public void When_lines_are_defined_Then_each_has_one_definition_with_its_own_slug()
    {
        Assert.Equal(Enum.GetValues<CosmeticLine>(), Categories.Lines.Select(l => l.Line));
        Assert.Equal(Categories.Lines.Count, Categories.Lines.Select(l => l.Slug).Distinct().Count());
        Assert.All(Categories.Lines, l => Assert.Contains(l.Categories, c => c.Key == l.Base));
        Assert.All(Categories.Lines, l => Assert.All(l.Categories, c => Assert.Equal(l.Line, c.Line)));
    }

    [Fact]
    public void When_line_words_are_read_Then_soap_is_boiled_and_perfume_is_mixed()
    {
        Assert.Equal(new LineWords("Зварити", "Варіння", "Варили", "Партію зварено", "Мило готове"), Categories.Line(CosmeticLine.Soap).Words);
        Assert.Equal(new LineWords("Змішати", "Змішування", "Змішували", "Партію змішано", "Парфуми готові"), Categories.Line(CosmeticLine.Perfume).Words);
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

    [Fact]
    public void When_a_perfume_is_full_Then_nothing_is_missing()
    {
        var items = Categories.For(CosmeticLine.Perfume).Where(c => c.Required)
            .Select(c => Ing(c.Key, c.DefaultUnit, line: CosmeticLine.Perfume)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Perfume, "Парфум", "", 30, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        Assert.Empty(Categories.MissingRequired(recipe, Lookup(items)));
    }
}
