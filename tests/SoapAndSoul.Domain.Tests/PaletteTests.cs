using SoapAndSoul.Domain.Brewing;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class PaletteTests
{
    [Theory]
    [InlineData("#A1B2C3")]
    [InlineData("#a1b2c3")]
    [InlineData("#000000")]
    public void When_a_colour_is_well_formed_Then_it_is_valid(string hex) => Assert.True(Palette.IsValid(hex));

    [Theory]
    [InlineData("#abc")]
    [InlineData("#AABBCC\n")]
    [InlineData("red")]
    [InlineData("#GGGGGG")]
    [InlineData("#ＡＢＣＤＥＦ")] // full-width letters
    [InlineData("#٠١٢٣٤٥")] // Arabic-Indic digits, which a regular expression's \d would accept
    [InlineData("")]
    [InlineData(null)]
    [InlineData("#AABBCC;x")]
    [InlineData("AABBCCC")]
    [InlineData(" #AABBCC")]
    [InlineData("#AABBCC;background:url(x)")]
    public void When_a_colour_is_malformed_Then_it_is_invalid(string? hex) => Assert.False(Palette.IsValid(hex));

    [Fact]
    public void When_the_palette_is_listed_Then_the_colours_are_valid_upper_case_and_unique()
    {
        Assert.Equal(12, Palette.Colors.Count);
        Assert.All(Palette.Colors, c =>
        {
            Assert.True(Palette.IsValid(c.Hex), c.Name);
            Assert.Equal(c.Hex.ToUpperInvariant(), c.Hex);
        });
        Assert.Equal(Palette.Colors.Count, Palette.Colors.Select(c => c.Hex).Distinct().Count());
        Assert.Equal(Palette.Colors.Count, Palette.Colors.Select(c => c.Name).Distinct().Count());
    }

    [Theory]
    [InlineData(ArtRole.Fill, true)]
    [InlineData(ArtRole.Tint, true)]
    [InlineData(ArtRole.Inclusion, true)]
    [InlineData(ArtRole.Decor, true)]
    [InlineData(ArtRole.None, false)]
    [InlineData(ArtRole.Vessel, false)]
    [InlineData(ArtRole.Wick, false)]
    [InlineData(ArtRole.Scent, false)]
    [InlineData(ArtRole.Wrap, false)]
    public void When_an_art_role_is_asked_Then_only_the_drawn_with_colour_roles_use_colour(ArtRole role, bool expected) =>
        Assert.Equal(expected, Palette.UsesColor(role));

    [Fact]
    public void When_the_categories_are_listed_Then_the_ones_with_a_colour_are_the_expected_ones()
    {
        var colored = Categories.Lines.SelectMany(l => l.Categories).Where(c => Palette.UsesColor(c.Art)).Select(c => c.Key).ToHashSet();

        Assert.Equal(
            new HashSet<CategoryKey> { CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Extract, CategoryKey.PerfumeBase, CategoryKey.Wax, CategoryKey.Dye, CategoryKey.Decor },
            colored);
    }

    [Fact]
    public void When_a_colour_is_normalized_Then_it_is_upper_case_and_null_stays_null()
    {
        Assert.Equal("#A1B2C3", Palette.Normalize("#a1b2c3"));
        Assert.Null(Palette.Normalize(null));
    }

    [Theory]
    [InlineData(CategoryKey.Mold, CosmeticLine.Soap)]
    [InlineData(CategoryKey.Fragrance, CosmeticLine.Soap)]
    [InlineData(CategoryKey.EssentialOil, CosmeticLine.Soap)]
    [InlineData(CategoryKey.Packaging, CosmeticLine.Soap)]
    [InlineData(CategoryKey.Tools, CosmeticLine.Soap)]
    [InlineData(CategoryKey.Bottle, CosmeticLine.Perfume)]
    [InlineData(CategoryKey.Fragrance, CosmeticLine.Perfume)]
    [InlineData(CategoryKey.Container, CosmeticLine.Candle)]
    [InlineData(CategoryKey.Wick, CosmeticLine.Candle)]
    [InlineData(CategoryKey.Fragrance, CosmeticLine.Candle)]
    [InlineData(CategoryKey.Packaging, CosmeticLine.Candle)]
    public void When_a_category_without_colour_has_one_Then_the_ingredient_is_invalid(CategoryKey category, CosmeticLine line)
    {
        var def = Categories.Get(line, category);
        var ing = Ing(category, def.DefaultUnit, capacity: def.HasCapacity ? 100 : null, line: line) with { Color = "#AABBCC" };

        Assert.Contains(nameof(IngredientDto.Color), IngredientValidator.Validate(ing).Keys);
        Assert.True(IngredientValidator.Validate(ing with { Color = null }).IsValid);
    }

    [Theory]
    [InlineData(CategoryKey.Pigment, CosmeticLine.Soap)]
    [InlineData(CategoryKey.SoapBase, CosmeticLine.Soap)]
    [InlineData(CategoryKey.Extract, CosmeticLine.Soap)]
    [InlineData(CategoryKey.PerfumeBase, CosmeticLine.Perfume)]
    [InlineData(CategoryKey.Wax, CosmeticLine.Candle)]
    [InlineData(CategoryKey.Dye, CosmeticLine.Candle)]
    [InlineData(CategoryKey.Decor, CosmeticLine.Candle)]
    public void When_a_category_with_colour_has_one_Then_the_ingredient_is_valid(CategoryKey category, CosmeticLine line)
    {
        var def = Categories.Get(line, category);
        var ing = Ing(category, def.DefaultUnit, line: line) with { Color = "#a1b2c3" };

        Assert.True(IngredientValidator.Validate(ing).IsValid);
    }

    [Theory]
    [InlineData("#abc")]
    [InlineData("red")]
    [InlineData("#AABBCC\n")]
    [InlineData("")]
    [InlineData("#AABBCC;x")]
    public void When_the_colour_is_malformed_Then_the_ingredient_is_invalid_with_a_ukrainian_message(string hex)
    {
        var ing = Ing(CategoryKey.Pigment, MeasureUnit.Drop) with { Color = hex };

        var errors = IngredientValidator.Validate(ing);

        Assert.Equal("Колір має бути у вигляді #RRGGBB.", Assert.Single(errors[nameof(IngredientDto.Color)]));
    }

    [Fact]
    public void When_ingredients_have_colours_Then_the_picture_layers_carry_them_in_plan_order()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 84, uses: 100);
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram) with { Color = "#F3EAD9" };
        var violet = Ing(CategoryKey.Pigment, MeasureUnit.Drop) with { Color = "#8E6AD8" };
        var plain = Ing(CategoryKey.Pigment, MeasureUnit.Drop);
        IngredientDto[] all = [mold, soapBase, violet, plain];
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 84, 0, 1, null, [.. all.Select(i => new RecipeItemDto(i.Id, 1))]);
        var plan = BrewPlan.For(recipe, Lookup(all));

        var art = BrewArt.For(CosmeticLine.Soap, plan, new HashSet<Guid>(plan.Checklist.Select(i => i.Ingredient.Id)), null, false, 1);

        Assert.Equal(["#F3EAD9"], art.Layer(ArtRole.Fill).Colors);
        Assert.Equal(["#8E6AD8", null], art.Layer(ArtRole.Tint).Colors);
    }

    [Fact]
    public void When_an_ingredient_has_a_malformed_colour_Then_the_picture_ignores_it()
    {
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram) with { Color = "red;background:url(x)" };
        var pigment = Ing(CategoryKey.Pigment, MeasureUnit.Drop) with { Color = "#AABBCC\n" };
        IngredientDto[] all = [soapBase, pigment];
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 84, 0, 1, null, [.. all.Select(i => new RecipeItemDto(i.Id, 1))]);
        var plan = BrewPlan.For(recipe, Lookup(all));

        var art = BrewArt.For(CosmeticLine.Soap, plan, new HashSet<Guid>(plan.Checklist.Select(i => i.Ingredient.Id)), null, false, 1);

        Assert.Equal([null], art.Layer(ArtRole.Fill).Colors);
        Assert.Equal([null], art.Layer(ArtRole.Tint).Colors);
    }
}
