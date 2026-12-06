using SoapAndSoul.Domain.Catalog;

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
}
