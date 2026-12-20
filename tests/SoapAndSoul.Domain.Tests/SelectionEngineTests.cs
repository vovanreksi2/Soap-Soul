using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Selection;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class SelectionEngineTests
{
    private readonly SelectionEngine _engine = SelectionEngine.Default;

    [Fact]
    public void When_an_ingredient_is_picked_Then_it_starts_at_the_typical_amount()
    {
        var pigment = Ing(CategoryKey.Pigment, MeasureUnit.Drop, typical: 3);

        var result = _engine.Toggle(CosmeticLine.Soap, [], 0, pigment, Lookup(pigment));

        Assert.True(result.Added);
        Assert.Equal([new RecipeItemDto(pigment.Id, 3)], result.Items);
        Assert.False(result.ClosePicker);
    }

    [Fact]
    public void When_a_selected_ingredient_is_picked_again_Then_it_is_removed()
    {
        var pigment = Ing(CategoryKey.Pigment, MeasureUnit.Drop);

        var result = _engine.Toggle(CosmeticLine.Soap, [new(pigment.Id, 3)], 0, pigment, Lookup(pigment));

        Assert.False(result.Added);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void When_a_mold_is_picked_Then_it_replaces_the_previous_mold_sets_weight_and_resizes_the_base()
    {
        var oldMold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 100);
        var newMold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 120);
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, typical: 100);
        RecipeItemDto[] items = [new(oldMold.Id, 1), new(soapBase.Id, 100)];

        var result = _engine.Toggle(CosmeticLine.Soap, items, 100, newMold, Lookup(oldMold, newMold, soapBase));

        Assert.Equal(120, result.Weight);
        Assert.Equal([new RecipeItemDto(soapBase.Id, 120), new RecipeItemDto(newMold.Id, 1)], result.Items);
        Assert.True(result.ClosePicker);
    }

    [Fact]
    public void When_a_candle_container_is_picked_Then_it_sets_the_wax_amount_and_the_candle_keeps_no_weight()
    {
        var oldJar = Ing(CategoryKey.Container, MeasureUnit.Piece, capacity: 85);
        var jar = Ing(CategoryKey.Container, MeasureUnit.Piece, capacity: 170);
        var wax = Ing(CategoryKey.Wax, MeasureUnit.Gram, typical: 100);
        RecipeItemDto[] items = [new(oldJar.Id, 1), new(wax.Id, 85)];

        var result = _engine.Toggle(CosmeticLine.Candle, items, null, jar, Lookup(oldJar, jar, wax));

        Assert.Null(result.Weight); // a candle has no weight (decision 18)
        Assert.Equal([new RecipeItemDto(wax.Id, 170), new RecipeItemDto(jar.Id, 1)], result.Items);
    }

    [Fact]
    public void When_a_candle_container_is_picked_into_a_recipe_that_still_holds_a_weight_Then_the_weight_is_dropped()
    {
        var jar = Ing(CategoryKey.Container, MeasureUnit.Piece, capacity: 170);

        var result = _engine.Toggle(CosmeticLine.Candle, [], 85, jar, Lookup(jar));

        Assert.Null(result.Weight);
    }

    [Fact]
    public void When_wax_is_picked_after_a_container_Then_it_fills_the_container()
    {
        var jar = Ing(CategoryKey.Container, MeasureUnit.Piece, capacity: 170);
        var wax = Ing(CategoryKey.Wax, MeasureUnit.Gram, typical: 100);

        var result = _engine.Toggle(CosmeticLine.Candle, [new(jar.Id, 1)], 170, wax, Lookup(jar, wax));

        Assert.Contains(new RecipeItemDto(wax.Id, 170), result.Items);
    }

    [Fact]
    public void When_a_candle_fragrance_is_picked_Then_it_starts_at_zero_not_at_its_stored_portion()
    {
        var fragrance = Ing(CategoryKey.CandleFragrance, MeasureUnit.Gram, typical: 14);

        var result = _engine.Toggle(CosmeticLine.Candle, [], 0, fragrance, Lookup(fragrance));

        Assert.Equal([new RecipeItemDto(fragrance.Id, 0)], result.Items);
    }

    [Fact]
    public void When_wax_is_picked_without_a_container_Then_it_starts_at_zero()
    {
        var wax = Ing(CategoryKey.Wax, MeasureUnit.Gram, typical: 100);

        var result = _engine.Toggle(CosmeticLine.Candle, [], 0, wax, Lookup(wax));

        Assert.Equal([new RecipeItemDto(wax.Id, 0)], result.Items);
    }

    [Fact]
    public void When_candle_packaging_is_picked_Then_it_starts_at_its_typical_portion()
    {
        var box = Ing(CategoryKey.Packaging, MeasureUnit.Piece, typical: 2);

        var result = _engine.Toggle(CosmeticLine.Candle, [], 0, box, Lookup(box));

        Assert.Equal([new RecipeItemDto(box.Id, 2)], result.Items);
    }

    [Fact]
    public void When_a_base_is_picked_with_a_mold_Then_it_fills_the_mold()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 90);
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, typical: 100);

        var result = _engine.Toggle(CosmeticLine.Soap, [new(mold.Id, 1)], 90, soapBase, Lookup(mold, soapBase));

        Assert.Contains(new RecipeItemDto(soapBase.Id, 90), result.Items);
    }

    [Fact]
    public void When_a_base_is_picked_without_a_mold_Then_it_uses_the_typical_amount()
    {
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram, typical: 100);

        var result = _engine.Toggle(CosmeticLine.Soap, [], 0, soapBase, Lookup(soapBase));

        Assert.Equal([new RecipeItemDto(soapBase.Id, 100)], result.Items);
    }

    [Fact]
    public void When_an_essential_oil_is_picked_Then_fragrances_are_removed_with_a_notice()
    {
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 15);
        var oil = Ing(CategoryKey.EssentialOil, MeasureUnit.Drop, typical: 12);

        var result = _engine.Toggle(CosmeticLine.Soap, [new(fragrance.Id, 15)], 0, oil, Lookup(fragrance, oil));

        Assert.Equal([new RecipeItemDto(oil.Id, 12)], result.Items);
        Assert.Equal(["Запашки прибрано"], result.Notices);
    }

    [Fact]
    public void When_perfume_fragrances_are_combined_Then_none_is_removed()
    {
        var a = Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 10);
        var b = Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 5);

        var result = _engine.Toggle(CosmeticLine.Perfume, [new(a.Id, 10)], 0, b, Lookup(a, b));

        Assert.Equal(2, result.Items.Count);
        Assert.Empty(result.Notices);
    }

    [Fact]
    public void When_a_shared_fragrance_is_added_to_perfume_Then_exclusivity_with_essential_oil_does_not_apply()
    {
        // Soap removes fragrances when an essential oil is added; the rule is the line's, not the category's.
        var oil = Ing(CategoryKey.EssentialOil, MeasureUnit.Drop, typical: 12);
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 10);

        var result = _engine.Toggle(CosmeticLine.Perfume, [new(oil.Id, 12)], 0, fragrance, Lookup(oil, fragrance));

        Assert.Equal(2, result.Items.Count);
        Assert.Empty(result.Notices);
    }

    [Fact]
    public void When_the_amount_is_set_below_zero_Then_it_becomes_zero()
    {
        var id = Guid.NewGuid();
        var items = SelectionEngine.SetAmount([new(id, 3)], id, -5);
        Assert.Equal(0, items[0].Amount);
    }

    [Theory]
    [InlineData(CategoryKey.Container, CategoryKey.CandleMold)]
    [InlineData(CategoryKey.CandleMold, CategoryKey.Container)]
    public void When_a_container_or_a_mold_is_picked_Then_the_other_is_removed_without_an_aroma_notice(CategoryKey picked, CategoryKey present)
    {
        var old = Ing(present, MeasureUnit.Piece, capacity: 100);
        var added = Ing(picked, MeasureUnit.Piece, capacity: 170);
        var wax = Ing(CategoryKey.Wax, MeasureUnit.Gram);

        var result = _engine.Toggle(CosmeticLine.Candle, [new(old.Id, 1), new(wax.Id, 100)], 100, added, Lookup(old, added, wax));

        // The wax follows the new vessel's capacity.
        Assert.Equal([new RecipeItemDto(wax.Id, 170), new RecipeItemDto(added.Id, 1)], result.Items);
        Assert.Empty(result.Notices);
    }

    [Fact]
    public void When_a_mold_replaces_a_mold_Then_the_new_one_sets_the_wax()
    {
        var oldMold = Ing(CategoryKey.CandleMold, MeasureUnit.Piece, capacity: 100);
        var newMold = Ing(CategoryKey.CandleMold, MeasureUnit.Piece, capacity: 150);
        var wax = Ing(CategoryKey.Wax, MeasureUnit.Gram);

        var result = _engine.Toggle(CosmeticLine.Candle, [new(oldMold.Id, 1), new(wax.Id, 100)], 100, newMold, Lookup(oldMold, newMold, wax));

        Assert.Equal([new RecipeItemDto(wax.Id, 150), new RecipeItemDto(newMold.Id, 1)], result.Items);
    }
}
