using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class AmountsTests
{
    [Theory]
    [InlineData(0.3, 0.1)]
    [InlineData(1, 0.5)]
    [InlineData(9.5, 0.5)]
    [InlineData(10, 1)]
    [InlineData(49, 1)]
    [InlineData(50, 5)]
    [InlineData(199, 5)]
    [InlineData(200, 10)]
    [InlineData(450, 10)]
    public void When_grams_are_stepped_Then_the_step_depends_on_the_value(double value, double step)
    {
        Assert.Equal((decimal)step, Amounts.Fine(MeasureUnit.Gram, (decimal)value));
        Assert.Equal((decimal)step, Amounts.Fine(MeasureUnit.Milliliter, (decimal)value));
    }

    [Theory]
    [InlineData(MeasureUnit.Drop, 3)]
    [InlineData(MeasureUnit.Drop, 300)]
    [InlineData(MeasureUnit.Piece, 2)]
    [InlineData(MeasureUnit.Pair, 2)]
    [InlineData(MeasureUnit.Pair, 150)]
    public void When_drops_or_pieces_are_stepped_Then_the_step_is_always_one(MeasureUnit unit, double value)
    {
        Assert.Equal(1, Amounts.Fine(unit, (decimal)value));
        Assert.Equal((decimal)value + 1, Amounts.Up(unit, (decimal)value));
        Assert.Equal((decimal)value - 1, Amounts.Down(unit, (decimal)value));
    }

    [Theory]
    [InlineData(0.5, 0.6)]
    [InlineData(1, 1.5)]
    [InlineData(9.5, 10)]
    [InlineData(10, 11)]
    [InlineData(49, 50)]
    [InlineData(50, 55)]
    [InlineData(199, 200)]
    [InlineData(200, 210)]
    public void When_stepped_up_Then_the_value_moves_by_the_step_of_its_range(double value, double expected) =>
        Assert.Equal((decimal)expected, Amounts.Up(MeasureUnit.Gram, (decimal)value));

    [Theory]
    [InlineData(20, 19)]
    [InlineData(50, 49)]
    [InlineData(10, 9.5)]
    [InlineData(1, 0.9)]
    [InlineData(200, 195)]
    [InlineData(210, 200)]
    [InlineData(5, 4.5)]
    public void When_stepped_down_Then_the_step_of_the_range_below_is_used(double value, double expected) =>
        Assert.Equal((decimal)expected, Amounts.Down(MeasureUnit.Gram, (decimal)value));

    [Fact]
    public void When_a_typed_value_is_off_the_grid_Then_a_step_snaps_it_onto_the_grid()
    {
        Assert.Equal(13, Amounts.Up(MeasureUnit.Gram, 12.3m));
        Assert.Equal(12, Amounts.Down(MeasureUnit.Gram, 12.3m));
    }

    [Fact]
    public void When_stepped_down_Then_the_amount_never_reaches_zero()
    {
        Assert.Equal(0.1m, Amounts.Down(MeasureUnit.Gram, 0.1m));
        Assert.Equal(0.1m, Amounts.Down(MeasureUnit.Milliliter, 0.5m, Amounts.CoarseFactor));
        Assert.Equal(1, Amounts.Down(MeasureUnit.Drop, 1));
        Assert.Equal(1, Amounts.Down(MeasureUnit.Pair, 1));
        Assert.Equal(1, Amounts.Min(MeasureUnit.Pair));
        Assert.Equal(1, Amounts.Down(MeasureUnit.Piece, 3, Amounts.CoarseFactor));
    }

    [Fact]
    public void When_the_coarse_step_is_used_Then_it_is_five_fine_steps()
    {
        Assert.Equal(25, Amounts.Up(MeasureUnit.Gram, 20, Amounts.CoarseFactor));
        Assert.Equal(15, Amounts.Down(MeasureUnit.Gram, 20, Amounts.CoarseFactor));
        Assert.Equal(11, Amounts.Up(MeasureUnit.Drop, 6, Amounts.CoarseFactor));
    }

    [Fact]
    public void When_presets_are_listed_Then_they_are_the_typical_portion_and_other_recipes_amounts_sorted_and_distinct()
    {
        var ingredient = Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 10);
        var current = Recipe(ingredient, 99);
        var presets = Amounts.Presets(ingredient, [current, Recipe(ingredient, 6), Recipe(ingredient, 15), Recipe(ingredient, 6), Recipe(ingredient, 10)], current.Id);
        Assert.Equal([6m, 10m, 15m], presets);
    }

    [Fact]
    public void When_there_are_more_than_five_amounts_Then_the_typical_portion_and_the_most_frequent_are_kept()
    {
        var ingredient = Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 10);
        var recipes = new[] { 1, 2, 3, 4, 5, 5, 4, 4, 7 }.Select(a => Recipe(ingredient, a)).ToList();
        var presets = Amounts.Presets(ingredient, recipes, Guid.NewGuid());
        Assert.Equal(5, presets.Count);
        Assert.Contains(10m, presets);
        Assert.Contains(4m, presets);
        Assert.Contains(5m, presets);
        Assert.Equal(presets.Order(), presets);
    }

    [Fact]
    public void When_the_amount_is_typed_by_hand_Then_the_stored_portion_is_not_a_preset()
    {
        var fragrance = Ing(CategoryKey.CandleFragrance, MeasureUnit.Gram, typical: 14);
        var current = Recipe(fragrance, 99);

        Assert.Equal([8m], Amounts.Presets(fragrance, [current, Recipe(fragrance, 8)], current.Id));
        Assert.Empty(Amounts.Presets(fragrance, [current], current.Id));
    }

    private static RecipeDto Recipe(IngredientDto ingredient, decimal amount) =>
        new(Guid.NewGuid(), CosmeticLine.Soap, "R", "", 0, 0, 1, null, [new RecipeItemDto(ingredient.Id, amount)]);

    [Theory]
    [InlineData(0)]
    [InlineData(0.05)]
    [InlineData(0.1)]
    public void When_the_value_is_at_or_below_the_minimum_Then_down_never_raises_it(double value)
    {
        Assert.Equal((decimal)value, Amounts.Down(MeasureUnit.Gram, (decimal)value));
        Assert.Equal((decimal)value, Amounts.Down(MeasureUnit.Gram, (decimal)value, Amounts.CoarseFactor));
    }

    [Theory]
    [InlineData(MeasureUnit.Gram, 50, 1)]
    [InlineData(MeasureUnit.Gram, 20, 1)]
    [InlineData(MeasureUnit.Gram, 100, 5)]
    [InlineData(MeasureUnit.Drop, 7, 1)]
    public void When_down_is_applied_Then_the_labelled_step_is_the_one_it_moves_by(MeasureUnit unit, double value, double step)
    {
        Assert.Equal((decimal)step, Amounts.FineBelow(unit, (decimal)value));
        Assert.Equal((decimal)(value - step), Amounts.Down(unit, (decimal)value));
    }
}
