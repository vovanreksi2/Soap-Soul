using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Tests;

public class IngredientTagsTests
{
    [Theory]
    [InlineData("Форма пластикова", "Пластик")]
    [InlineData("Жетон 85 г форма Пластиковая", "Пластик")]
    [InlineData("Форма з пластини", "Пластик")]
    [InlineData("Форма силіконова Троянда", "Силікон")]
    [InlineData("Форма для мила Еліт", "Силікон")]
    [InlineData("Форма дерев’яна", "Дерево")]
    [InlineData("Форма для мила Пінгвін", "Інший")]
    [InlineData("", "Інший")]
    public void When_a_mold_name_is_read_Then_the_material_follows_the_rules(string name, string expected) =>
        Assert.Equal(expected, IngredientTags.MaterialOf(name));

    [Fact]
    public void When_a_stem_is_inside_a_word_Then_it_does_not_match() =>
        Assert.Equal("Інший", IngredientTags.MaterialOf("Форма суперпластикова"));

    [Fact]
    public void When_both_materials_are_named_Then_the_first_rule_wins() =>
        Assert.Equal("Пластик", IngredientTags.MaterialOf("Форма пластикова силіконова"));

    [Theory]
    [InlineData(0, "до 50 г")]
    [InlineData(49.9, "до 50 г")]
    [InlineData(50, "50–100 г")]
    [InlineData(99.9, "50–100 г")]
    [InlineData(100, "100–150 г")]
    [InlineData(149.9, "100–150 г")]
    [InlineData(150, "від 150 г")]
    [InlineData(1000, "від 150 г")]
    public void When_a_capacity_is_banded_Then_the_edges_belong_to_the_band_above(double capacity, string expected) =>
        Assert.Equal(expected, IngredientTags.SizeOf((decimal)capacity, "г"));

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
        foreach (var definition in Categories.Lines.SelectMany(l => l.Categories))
        {
            var expected = new List<TagFilter>();
            if (Palette.UsesColor(definition.Art)) expected.Add(TagFilter.Color);
            if (definition.Key == CategoryKey.Mold) expected.AddRange([TagFilter.Material, TagFilter.Size]);
            Assert.Equal(expected, definition.TagFilters);
        }
        Assert.Equal([TagFilter.Color], Categories.Definition(CategoryKey.Pigment)!.TagFilters);
        Assert.Equal([TagFilter.Color], Categories.Definition(CategoryKey.Dye)!.TagFilters);
        Assert.Equal([TagFilter.Material, TagFilter.Size], Categories.Definition(CategoryKey.Mold)!.TagFilters);
        Assert.Empty(Categories.Definition(CategoryKey.Fragrance)!.TagFilters);
        Assert.Empty(Categories.Definition(CategoryKey.Bottle)!.TagFilters);
    }
}
