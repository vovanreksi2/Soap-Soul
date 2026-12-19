using SoapAndSoul.Domain.Brewing;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Text;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class BrewPlanTests
{
    [Fact]
    public void When_soap_is_planned_Then_the_checklist_follows_the_slots_and_leaves_the_mold_to_the_count_band()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 84, uses: 100);
        var soapBase = Ing(CategoryKey.SoapBase, MeasureUnit.Gram);
        var pigment = Ing(CategoryKey.Pigment, MeasureUnit.Drop);
        var box = Ing(CategoryKey.Packaging, MeasureUnit.Piece);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 84, 0, 6, null,
            [new(box.Id, 1), new(pigment.Id, 3), new(Guid.NewGuid(), 5), new(soapBase.Id, 84), new(mold.Id, 1)]);

        var plan = BrewPlan.For(recipe, Lookup(mold, soapBase, pigment, box));

        Assert.Equal([soapBase.Id, pigment.Id, box.Id], plan.Checklist.Select(i => i.Ingredient.Id));
        Assert.Equal([84m, 3m, 1m], plan.Checklist.Select(i => i.PerPiece));
        Assert.Equal(mold.Id, Assert.Single(plan.Reusable).Ingredient.Id);
    }

    [Fact]
    public void When_perfume_is_planned_Then_bottles_stay_in_the_checklist_because_they_are_used_up()
    {
        var bottle = Ing(CategoryKey.Bottle, MeasureUnit.Piece, capacity: 10);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Perfume, "Парфум", "", 10, 0, 6, null, [new(bottle.Id, 1)]);

        var plan = BrewPlan.For(recipe, Lookup(bottle));

        Assert.Single(plan.Checklist);
        Assert.Empty(plan.Reusable);
    }

    [Fact]
    public void When_a_consumable_is_planned_Then_it_is_ticked_once_with_its_batch_amount_in_every_line()
    {
        foreach (var line in Categories.Lines)
        {
            var gloves = Ing(CategoryKey.Tools, MeasureUnit.Pair, typical: 2);
            var recipe = new RecipeDto(Guid.NewGuid(), line.Line, "R", "", 10, 0, 6, null, [new(gloves.Id, 2)]);

            var item = Assert.Single(BrewPlan.For(recipe, Lookup(gloves)).Checklist);

            Assert.Equal(gloves.Id, item.Ingredient.Id);
            Assert.True(item.Category.PerBatch);
            Assert.Equal(2m, item.PerPiece);
        }
    }

    [Fact]
    public void When_a_batch_amount_is_per_batch_Then_it_is_not_multiplied_by_the_pieces()
    {
        var amount = Formatting.BatchAmount(2m, MeasureUnit.Pair);

        Assert.Equal("2 пар", amount.Total);
        Assert.Equal("на партію", amount.Working);
    }

    [Theory]
    [InlineData(200, MeasureUnit.Gram, 6, "1,2 кг", "200 г × 6")]
    [InlineData(84, MeasureUnit.Gram, 6, "504 г", "84 г × 6")]
    [InlineData(250, MeasureUnit.Milliliter, 4, "1 л", "250 мл × 4")]
    [InlineData(12, MeasureUnit.Drop, 6, "72 крап", "12 крап × 6 ≈ 3,6 мл")]
    [InlineData(3, MeasureUnit.Drop, 6, "18 крап", "3 крап × 6")]
    [InlineData(1, MeasureUnit.Piece, 12, "12 шт", "1 шт × 12")]
    [InlineData(84, MeasureUnit.Gram, 150, "12,6 кг", "84 г × 150")]   // not «13 кг»: 400 g off
    [InlineData(2.5, MeasureUnit.Gram, 7, "17,5 г", "2,5 г × 7")]
    public void When_a_batch_amount_is_formatted_Then_it_shows_the_total_and_how_it_adds_up(double perPiece, MeasureUnit unit, int pieces, string total, string working)
    {
        var amount = Formatting.BatchAmount((decimal)perPiece, unit, pieces);

        Assert.Equal(total, amount.Total);
        Assert.Equal(working, amount.Working);
    }
}
