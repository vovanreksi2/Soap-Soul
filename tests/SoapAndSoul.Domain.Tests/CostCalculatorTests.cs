using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Costing;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class CostCalculatorTests
{
    [Fact]
    public void When_priced_in_grams_Then_the_cost_is_price_over_quantity() =>
        Assert.Equal(0.42m, CostCalculator.UnitPrice(MeasureUnit.Gram, 1000, 420));

    [Fact]
    public void When_measured_in_drops_Then_the_cost_uses_millilitres_at_20_drops_per_ml() =>
        Assert.Equal(1.05m, CostCalculator.UnitPrice(MeasureUnit.Drop, 10, 210));

    [Fact]
    public void When_a_mold_is_reusable_Then_its_cost_is_amortized_over_its_uses() =>
        Assert.Equal(1.8m, CostCalculator.UnitPrice(MeasureUnit.Piece, 1, 180, usesPerItem: 100));

    [Fact]
    public void When_purchase_data_is_missing_Then_the_cost_is_zero() =>
        Assert.Equal(0, CostCalculator.UnitPrice(MeasureUnit.Gram, 0, 100));

    [Fact]
    public void When_a_recipe_is_costed_Then_items_are_summed_and_deleted_ingredients_skipped()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, price: 180, capacity: 100, uses: 100);
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, qty: 1000, price: 420);
        RecipeItemDto[] items = [new(mold.Id, 1), new(soapBase.Id, 100), new(Guid.NewGuid(), 5)];

        Assert.Equal(1.8m + 42m, CostCalculator.RecipeCost(items, Lookup(mold, soapBase)));
    }
}
