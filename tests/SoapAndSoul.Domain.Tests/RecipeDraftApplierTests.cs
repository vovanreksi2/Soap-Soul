using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Drafts;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class RecipeDraftApplierTests
{
    private static RecipeDto Recipe(params RecipeItemDto[] items) =>
        new(Guid.NewGuid(), CosmeticLine.Soap, "Без назви", "", 0, 0, 1, null, items);

    private static RecipeDraftDto Draft(params RecipeDraftItemDto[] items) => new(null, null, null, null, items, []);

    private static RecipeDraftItemDto Item(IngredientDto? ing, decimal? amount = null, MeasureUnit? unit = null, string spoken = "щось") =>
        new(spoken, ing?.Id, ing?.Category, amount, unit);

    [Fact]
    public void When_a_draft_is_applied_Then_ingredients_go_through_the_selection_rules()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 120);
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, typical: 100);
        var lookup = Lookup(mold, soapBase);

        var result = RecipeDraftApplier.Apply(Recipe(), Draft(Item(soapBase), Item(mold)), lookup);

        Assert.Equal(120, result.Recipe.Weight);
        Assert.Equal([new RecipeItemDto(soapBase.Id, 120), new RecipeItemDto(mold.Id, 1)], result.Recipe.Items);
    }

    [Fact]
    public void When_a_candle_draft_gives_a_weight_and_a_container_Then_the_wax_follows_the_container_and_no_weight_is_kept()
    {
        var jar = Ing(CategoryKey.Container, MeasureUnit.Piece, capacity: 170);
        var wax = Ing(CategoryKey.Wax, MeasureUnit.Gram);
        var candle = Recipe() with { Line = CosmeticLine.Candle, Weight = null };

        var result = RecipeDraftApplier.Apply(candle, Draft(Item(jar), Item(wax)) with { Weight = 200 }, Lookup(jar, wax));

        Assert.Null(result.Recipe.Weight);
        Assert.Equal([new RecipeItemDto(jar.Id, 1), new RecipeItemDto(wax.Id, 170)], result.Recipe.Items);
    }

    [Fact]
    public void When_a_draft_for_perfume_names_a_soap_fragrance_Then_it_is_applied_and_a_candle_fragrance_is_unmatched()
    {
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 10);
        var candle = Ing(CategoryKey.CandleFragrance, MeasureUnit.Gram, typical: 14);
        var perfume = Recipe() with { Line = CosmeticLine.Perfume };

        var result = RecipeDraftApplier.Apply(perfume, Draft(Item(fragrance), Item(candle, spoken: "свічкова")), Lookup(fragrance, candle));

        Assert.Equal([new RecipeItemDto(fragrance.Id, 10)], result.Recipe.Items);
        Assert.Equal(["свічкова"], result.Unmatched);
    }

    [Fact]
    public void When_millilitres_are_dictated_for_a_drops_ingredient_Then_they_are_converted()
    {
        var oil = Ing(CategoryKey.EssentialOil, MeasureUnit.Drop, typical: 5);

        var result = RecipeDraftApplier.Apply(Recipe(), Draft(Item(oil, 1.5m, MeasureUnit.Milliliter)), Lookup(oil));

        Assert.Equal([new RecipeItemDto(oil.Id, 30)], result.Recipe.Items);
    }

    [Fact]
    public void When_the_unit_cannot_be_converted_Then_the_typical_amount_is_kept_with_a_notice()
    {
        var pigment = Ing(CategoryKey.Pigment, MeasureUnit.Drop, typical: 3);

        var result = RecipeDraftApplier.Apply(Recipe(), Draft(Item(pigment, 2, MeasureUnit.Gram)), Lookup(pigment));

        Assert.Equal([new RecipeItemDto(pigment.Id, 3)], result.Recipe.Items);
        Assert.Single(result.Notices);
    }

    [Fact]
    public void When_the_ingredient_is_already_in_the_recipe_Then_only_its_amount_changes()
    {
        var pigment = Ing(CategoryKey.Pigment, MeasureUnit.Drop, typical: 3);

        var result = RecipeDraftApplier.Apply(Recipe(new RecipeItemDto(pigment.Id, 3)), Draft(Item(pigment, 7)), Lookup(pigment));

        Assert.Equal([new RecipeItemDto(pigment.Id, 7)], result.Recipe.Items);
    }

    [Fact]
    public void When_ingredients_are_unknown_or_foreign_Then_they_are_reported_not_added()
    {
        var perfumeBase = Ing(CategoryKey.PerfumeBase, MeasureUnit.Milliliter);

        var result = RecipeDraftApplier.Apply(Recipe(),
            Draft(Item(null, spoken: "мед"), Item(perfumeBase, spoken: "спирт")), Lookup(perfumeBase));

        Assert.Empty(result.Recipe.Items);
        Assert.Equal(["мед", "спирт"], result.Unmatched);
    }

    [Fact]
    public void When_a_draft_is_applied_Then_only_dictated_fields_change_and_the_description_is_appended()
    {
        var recipe = Recipe() with { Name = "Лаванда", Description = "Крок 1.", TimeMinutes = 30, BatchSize = 2 };
        var draft = new RecipeDraftDto(null, "Крок 2.", null, 45, [], []);

        var result = RecipeDraftApplier.Apply(recipe, draft, Lookup()).Recipe;

        Assert.Equal("Лаванда", result.Name);
        Assert.Equal("Крок 1.\nКрок 2.", result.Description);
        Assert.Equal(45, result.TimeMinutes);
        Assert.Equal(2, result.BatchSize);
    }

    [Theory]
    [InlineData(MeasureUnit.Milliliter, MeasureUnit.Drop, 2, 40)]
    [InlineData(MeasureUnit.Drop, MeasureUnit.Milliliter, 10, 0.5)]
    [InlineData(MeasureUnit.Gram, MeasureUnit.Gram, 7, 7)]
    public void When_units_are_converted_Then_ml_and_drops_match(MeasureUnit from, MeasureUnit to, decimal amount, decimal expected) =>
        Assert.Equal(expected, Units.Convert(amount, from, to));

    [Fact]
    public void When_grams_are_dictated_for_a_drops_ingredient_Then_they_are_not_converted() =>
        Assert.Null(Units.Convert(1, MeasureUnit.Gram, MeasureUnit.Drop));
}
