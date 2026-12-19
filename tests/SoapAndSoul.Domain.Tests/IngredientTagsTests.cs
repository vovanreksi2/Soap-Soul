using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Tests;

public class IngredientTagsTests
{
    [Theory]
    [InlineData("Жетон Слава Україні! 85 г форма пластикова", "Пластик")]
    [InlineData("Форма для мила Подвійні сердечки міні (силікон)", "Силікон")]
    [InlineData("Силіконова форма Серце ніжне мале", "Силікон")]
    [InlineData("Півонія 3D еліт-форма", "Силікон")]
    [InlineData("Пластина Півсфери великі силікон", "Силікон")] // a plate is a shape; the material in its name wins
    [InlineData("Пластина з хризантемою, соняшниками, незабудками і трояндами", "Інший")] // no material named
    [InlineData("Форма для мила Пінгвін", "Інший")]
    [InlineData("Форма дерев’яна", "Дерево")]
    [InlineData("", "Інший")]
    public void When_a_mold_name_is_read_Then_the_material_follows_the_rules(string name, string expected) =>
        Assert.Equal(expected, IngredientTags.MaterialOf(name));

    [Fact]
    public void When_a_stem_is_inside_a_word_Then_it_does_not_match() =>
        Assert.Equal("Інший", IngredientTags.MaterialOf("Форма суперпластикова"));

    [Fact]
    public void When_both_materials_are_named_Then_silicone_wins() =>
        Assert.Equal("Силікон", IngredientTags.MaterialOf("Форма пластикова силіконова"));

    [Theory]
    [InlineData(49.9, "До 50 г")]
    [InlineData(0.1, "До 50 г")]
    [InlineData(50, "50–100 г")]
    [InlineData(99.9, "50–100 г")]
    [InlineData(100, "100–150 г")]
    [InlineData(149.9, "100–150 г")]
    [InlineData(150, "Від 150 г")]
    [InlineData(1000, "Від 150 г")]
    public void When_a_capacity_is_banded_Then_the_edges_belong_to_the_band_above(double capacity, string expected) =>
        Assert.Equal(expected, IngredientTags.SizeOf((decimal)capacity, "г"));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void When_the_capacity_is_zero_or_less_Then_there_is_no_size(double capacity) =>
        Assert.Null(IngredientTags.SizeOf((decimal)capacity, "г"));

    [Fact]
    public void When_the_size_chips_are_listed_Then_they_are_the_four_bands_of_the_unit() =>
        Assert.Equal(["До 50 г", "50–100 г", "100–150 г", "Від 150 г"],
            IngredientTags.Tags(TagFilter.Size, Categories.Definition(CategoryKey.Mold)!));

    [Fact]
    public void When_the_material_chips_are_listed_Then_they_end_with_other() =>
        Assert.Equal(["Силікон", "Пластик", "Дерево", "Інший"], IngredientTags.Tags(TagFilter.Material, Categories.Definition(CategoryKey.Mold)!));

    [Fact]
    public void When_a_colour_is_in_the_palette_Then_the_tag_is_its_name_in_any_case()
    {
        Assert.Equal("Рожевий", IngredientTags.ColorOf("#E39BC4"));
        Assert.Equal("Рожевий", IngredientTags.ColorOf("#e39bc4"));
    }

    [Theory]
    [InlineData("#123456")]
    [InlineData("#abcdef")]
    public void When_a_colour_is_valid_but_not_in_the_palette_Then_it_is_a_custom_colour(string hex) =>
        Assert.Equal(IngredientTags.CustomColor, IngredientTags.ColorOf(hex));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("red")]
    [InlineData("#AABBCC;background:url(x)")]
    [InlineData("#AABBCC\n")]
    public void When_there_is_no_valid_colour_Then_it_is_no_colour(string? hex) =>
        Assert.Equal(IngredientTags.NoColor, IngredientTags.ColorOf(hex));

    [Fact]
    public void When_the_colour_chips_are_listed_Then_the_palette_comes_first_then_custom_and_none()
    {
        var tags = IngredientTags.Tags(TagFilter.Color, Categories.Definition(CategoryKey.Pigment)!);
        Assert.Equal(Palette.Colors.Select(c => c.Name).Concat([IngredientTags.CustomColor, IngredientTags.NoColor]), tags);
    }

    [Fact]
    public void When_a_mold_has_no_capacity_Then_it_has_no_size_tag()
    {
        var mold = Categories.Definition(CategoryKey.Mold)!;
        var ingredient = new IngredientDto(Guid.NewGuid(), CategoryKey.Mold, "Форма", MeasureUnit.Piece, 1, [], null, 100, null);
        Assert.Null(IngredientTags.Of(TagFilter.Size, mold, ingredient));
        Assert.Equal("Інший", IngredientTags.Of(TagFilter.Material, mold, ingredient));
    }

    [Fact]
    public void When_categories_are_listed_Then_only_colour_categories_and_molds_have_filters()
    {
        TagFilter[] colour = [TagFilter.Color];
        TagFilter[] none = [];
        Assert.Equal(colour, Categories.Definition(CategoryKey.Pigment)!.TagFilters); // soap dye
        Assert.Equal(colour, Categories.Definition(CategoryKey.Dye)!.TagFilters); // candle dye
        Assert.Equal(colour, Categories.Definition(CategoryKey.SoapBase)!.TagFilters);
        Assert.Equal(colour, Categories.Definition(CategoryKey.Extract)!.TagFilters);
        Assert.Equal(colour, Categories.Definition(CategoryKey.Decor)!.TagFilters);
        Assert.Equal(colour, Categories.Definition(CategoryKey.Wax)!.TagFilters); // a Fill base is drawn with a colour too
        Assert.Equal(colour, Categories.Definition(CategoryKey.PerfumeBase)!.TagFilters);
        Assert.Equal([TagFilter.Material, TagFilter.Size], Categories.Definition(CategoryKey.Mold)!.TagFilters);
        foreach (var key in new[] { CategoryKey.Fragrance, CategoryKey.CandleFragrance, CategoryKey.EssentialOil, CategoryKey.Packaging, CategoryKey.Tools,
                     CategoryKey.Bottle, CategoryKey.Container, CategoryKey.Wick })
            Assert.Equal(none, Categories.Definition(key)!.TagFilters);
    }
}
