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

    [Theory]
    [InlineData(CategoryKey.Extract, MeasureUnit.Milliliter)] // a CO2 extract: 5 г sold for 150 грн, 1 г ≈ 1 мл
    [InlineData(CategoryKey.Dye, MeasureUnit.Gram)] // a liquid candle dye: 10 мл sold for 85 грн, 1 мл ≈ 1 г
    public void When_drops_become_millilitres_Then_the_item_cost_stays(CategoryKey category, MeasureUnit unit)
    {
        // The CategoryUnits migration: the amount and the portion ÷ 20, the pack as it was (drops were bought in ml).
        var before = Ing(category, MeasureUnit.Drop, typical: 3, qty: 5, price: 150);
        var after = before with { Unit = unit, TypicalAmount = 0.15m };
        var line = Categories.LinesOf(category)[0];
        RecipeDto Recipe(IngredientDto i, decimal amount) => new(Guid.NewGuid(), line, "R", "", 100, 0, 1, null, [new(i.Id, amount)]);

        Assert.Equal(4.5m, CostCalculator.RecipeCost(Recipe(before, 3), Lookup(before))); // 150 грн / (5 мл × 20 крап) × 3
        Assert.Equal(4.5m, CostCalculator.RecipeCost(Recipe(after, 0.15m), Lookup(after))); // 150 грн / 5 × 0,15
        Assert.Equal(CostCalculator.PurchaseCost(before, before.TypicalAmount), CostCalculator.PurchaseCost(after, after.TypicalAmount));
    }

    [Fact]
    public void When_a_mold_is_reusable_Then_its_cost_is_amortized_over_its_uses() =>
        Assert.Equal(1.8m, CostCalculator.UnitPrice(MeasureUnit.Piece, 1, 180, usesPerItem: 100));

    [Fact]
    public void When_purchase_data_is_missing_Then_the_cost_is_zero() =>
        Assert.Equal(0, CostCalculator.UnitPrice(MeasureUnit.Gram, 0, 100));

    [Fact]
    public void When_an_ingredient_has_several_packs_Then_the_cost_follows_the_chosen_one()
    {
        var oil = Ing(CategoryKey.Fragrance, MeasureUnit.Drop) with
        {
            Packs = [new(Guid.NewGuid(), 10, 45, false), new(Guid.NewGuid(), 50, 165, true), new(Guid.NewGuid(), 500, 1290, false)],
        };

        Assert.Equal(0.165m, CostCalculator.UnitPrice(oil)); // 165 грн / (50 мл × 20 крап)
        Assert.Equal(50, oil.ChosenPack()!.Quantity);
    }

    [Fact]
    public void When_an_ingredient_has_no_packs_Then_the_cost_is_zero() =>
        Assert.Equal(0, CostCalculator.UnitPrice(Ing(CategoryKey.SoapBase, MeasureUnit.Gram) with { Packs = [] }));

    [Fact]
    public void When_a_mold_has_a_chosen_pack_Then_its_cost_is_amortized()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, price: 180, capacity: 100, uses: 100);

        Assert.Equal(1.8m, CostCalculator.UnitPrice(mold));
    }

    [Fact]
    public void When_a_recipe_is_costed_Then_items_are_summed_and_deleted_ingredients_skipped()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, price: 180, capacity: 100, uses: 100);
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, qty: 1000, price: 420);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "R", "", 100, 0, 1, null,
            [new(mold.Id, 1), new(soapBase.Id, 100), new(Guid.NewGuid(), 5)]);

        Assert.Equal(1.8m + 42m, CostCalculator.RecipeCost(recipe, Lookup(mold, soapBase)));
    }

    [Fact]
    public void When_a_rate_is_set_Then_labour_is_the_rate_for_the_batch_time_shared_by_the_pieces_of_the_last_batch()
    {
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "R", "", 100, 90, 2, null, []);

        Assert.Equal(75m, CostCalculator.Labour(100, recipe)); // 100 грн/год × 1,5 год / 2 шт
        var made = recipe with { LastBatch = new RecipeBatchDto(Guid.NewGuid(), DateTimeOffset.UtcNow, 6) };
        Assert.Equal(25m, CostCalculator.Labour(100, made)); // shared by 6
    }

    [Fact]
    public void When_there_is_no_rate_or_no_time_Then_labour_is_zero()
    {
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "R", "", 100, 60, 1, null, []);

        Assert.Equal(0, CostCalculator.Labour(0, recipe));
        Assert.Equal(0, CostCalculator.Labour(100, recipe with { TimeMinutes = 0 }));
    }

    [Fact]
    public void When_a_piece_is_costed_with_a_rate_Then_it_is_split_into_materials_and_labour()
    {
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, qty: 1000, price: 400);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "R", "", 100, 30, 1, null, [new RecipeItemDto(soapBase.Id, 100)]);

        var cost = CostCalculator.PieceCost(recipe, Lookup(soapBase), 60);

        Assert.Equal(40, cost.Materials);
        Assert.Equal(30, cost.Labour);
        Assert.Equal(70, cost.Total);
    }

    [Theory]
    [InlineData(CosmeticLine.Soap)]
    [InlineData(CosmeticLine.Perfume)]
    [InlineData(CosmeticLine.Candle)]
    public void When_a_consumable_is_costed_Then_its_batch_cost_is_shared_by_the_pieces_of_the_batch(CosmeticLine line)
    {
        var gloves = Ing(CategoryKey.Tools, MeasureUnit.Pair, qty: 100, price: 250); // 2,50 грн a pair
        var recipe = new RecipeDto(Guid.NewGuid(), line, "R", "", 100, 0, 5, null, [new RecipeItemDto(gloves.Id, 2)]);

        Assert.Equal(1m, CostCalculator.RecipeCost(recipe, Lookup(gloves))); // 2 пар × 2,50 / 5 шт
        Assert.Equal(1m, CostCalculator.ItemCost(recipe, gloves, 2));
        Assert.Equal(5m, CostCalculator.PurchaseCost(gloves, 2)); // as bought: not per piece
        var made = recipe with { LastBatch = new RecipeBatchDto(Guid.NewGuid(), DateTimeOffset.UtcNow, 10) };
        Assert.Equal(0.5m, CostCalculator.RecipeCost(made, Lookup(gloves))); // the last batch's count
    }

    [Fact]
    public void When_a_batch_is_costed_Then_per_piece_items_scale_with_the_count_and_consumables_count_once()
    {
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, qty: 1000, price: 400);  // 0,40 грн/г
        var gloves = Ing(CategoryKey.Tools, MeasureUnit.Pair, qty: 100, price: 250);        // 2,50 грн/пар
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "R", "", 100, 60, 4, null,
            [new RecipeItemDto(soapBase.Id, 100), new RecipeItemDto(gloves.Id, 2)]);
        var lookup = Lookup(soapBase, gloves);

        Assert.Equal(40m * 4 + 5m, CostCalculator.BatchCost(recipe, lookup, 0, 4));
        Assert.Equal(40m * 10 + 5m, CostCalculator.BatchCost(recipe, lookup, 0, 10)); // gloves do not grow with the count
        Assert.Equal(40m * 4 + 5m + 30m, CostCalculator.BatchCost(recipe, lookup, 30, 4)); // labour: 30 грн/год × 1 год for the batch
    }

    [Fact]
    public void When_an_item_is_per_piece_Then_its_cost_does_not_depend_on_the_batch_size()
    {
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, qty: 1000, price: 400);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "R", "", 100, 0, 8, null, [new RecipeItemDto(soapBase.Id, 100)]);

        Assert.Equal(40m, CostCalculator.RecipeCost(recipe, Lookup(soapBase)));
    }
}
