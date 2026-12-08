using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class ValidationTests
{
    private static RecipeDto Recipe(params RecipeItemDto[] items) =>
        new(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 30, 1, null, items);

    [Fact]
    public void When_an_ingredient_is_valid_Then_it_passes() =>
        Assert.True(IngredientValidator.Validate(Ing(CategoryKey.Pigment, MeasureUnit.Drop, typical: 3, qty: 10, price: 90)).IsValid);

    [Fact]
    public void When_a_mold_has_no_capacity_Then_it_is_invalid()
    {
        var errors = IngredientValidator.Validate(Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: null));
        Assert.Contains(nameof(IngredientDto.Capacity), errors.Keys);
    }

    [Fact]
    public void When_the_unit_does_not_belong_to_the_category_Then_it_is_invalid()
    {
        var errors = IngredientValidator.Validate(Ing(CategoryKey.SoapBase, MeasureUnit.Drop, typical: 100, qty: 1000));
        Assert.Contains(nameof(IngredientDto.Unit), errors.Keys);
    }

    [Fact]
    public void When_the_category_belongs_to_another_line_Then_it_is_invalid()
    {
        var errors = IngredientValidator.Validate(Ing(CategoryKey.Bottle, MeasureUnit.Piece, capacity: 30));
        Assert.Contains(nameof(IngredientDto.Category), errors.Keys);
    }

    [Fact]
    public void When_a_recipe_has_two_molds_or_mixed_aromas_Then_it_is_invalid()
    {
        var m1 = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 100);
        var m2 = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 120);
        var f = Ing(CategoryKey.Fragrance, MeasureUnit.Drop);
        var e = Ing(CategoryKey.EssentialOil, MeasureUnit.Drop);

        var errors = RecipeValidator.Validate(Recipe(new(m1.Id, 1), new(m2.Id, 1), new(f.Id, 1), new(e.Id, 1)), Lookup(m1, m2, f, e));

        Assert.Equal(2, errors[nameof(RecipeDto.Items)].Length);
    }

    [Fact]
    public void When_a_recipe_has_unknown_or_foreign_ingredients_Then_it_is_invalid()
    {
        var bottle = Ing(CategoryKey.Bottle, MeasureUnit.Piece, capacity: 30, line: CosmeticLine.Perfume);

        var errors = RecipeValidator.Validate(Recipe(new(bottle.Id, 1), new(Guid.NewGuid(), 1)), Lookup(bottle));

        Assert.Equal(2, errors[nameof(RecipeDto.Items)].Length);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(0, false)]
    [InlineData(1000, false)]
    public void When_a_batch_count_is_checked_Then_it_must_be_between_1_and_999(int pieces, bool valid) =>
        Assert.Equal(valid, BatchValidator.Validate(new BatchRequest(pieces)).IsValid);

    [Fact]
    public void When_the_next_batch_is_proposed_Then_it_starts_from_the_last_batch_otherwise_the_recipe_count()
    {
        var recipe = Recipe() with { BatchSize = 6 };

        Assert.Equal(6, recipe.NextBatchSize());
        Assert.Equal(12, (recipe with { LastBatch = new RecipeBatchDto(Guid.NewGuid(), DateTimeOffset.UtcNow, 12) }).NextBatchSize());
    }

    [Fact]
    public void When_recency_is_computed_Then_the_newer_of_the_last_batch_and_the_creation_wins()
    {
        var created = new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
        var recipe = Recipe() with { CreatedAt = created };

        Assert.Equal(created, recipe.RecentAt());
        Assert.Equal(created.AddDays(2), (recipe with { LastBatch = new(Guid.NewGuid(), created.AddDays(2), 6) }).RecentAt());
        // A variant created today counts as recent even though its source was made earlier.
        Assert.Equal(created, (recipe with { LastBatch = new(Guid.NewGuid(), created.AddDays(-5), 6) }).RecentAt());
        Assert.Equal(DateTimeOffset.MinValue, (recipe with { CreatedAt = null }).RecentAt());
    }

    [Theory]
    [InlineData(6, 30, 95, true)]
    [InlineData(6, null, null, true)]
    [InlineData(6, 0, null, false)]
    [InlineData(6, 20000, null, false)]
    [InlineData(6, null, 0, false)]
    [InlineData(6, null, 2_000_000, false)]
    [InlineData(0, 30, null, false)]
    public void When_a_batch_carries_minutes_and_weight_Then_they_are_bounded(int pieces, int? minutes, int? weight, bool valid) =>
        Assert.Equal(valid, BatchValidator.Validate(new BatchRequest(pieces, minutes, weight)).IsValid);

    [Theory]
    [InlineData(0, true)]
    [InlineData(120.5, true)]
    [InlineData(-1, false)]
    [InlineData(1_000_000, false)]
    public void When_the_hourly_rate_is_set_Then_it_is_bounded(double rate, bool valid) =>
        Assert.Equal(valid, SettingsValidator.Validate(new SettingsDto((decimal)rate)).IsValid);
}
