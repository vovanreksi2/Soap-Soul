using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Selection;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class RecipeUndoTests
{
    private static readonly IngredientDto Mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 100);
    private static readonly IngredientDto Mold2 = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 80);
    private static readonly IngredientDto Base = Ing(CategoryKey.SoapBase, MeasureUnit.Gram);
    private static readonly IngredientDto Pigment = Ing(CategoryKey.Pigment, MeasureUnit.Gram);
    private static readonly IngredientDto Oil = Ing(CategoryKey.EssentialOil, MeasureUnit.Drop);
    private static readonly Func<Guid, IngredientDto?> Find = Lookup(Mold, Mold2, Base, Pigment, Oil);

    private static RecipeDto Recipe(decimal weight, string? photo, params RecipeItemDto[] items) =>
        new(Guid.NewGuid(), CosmeticLine.Soap, "R", "", weight, 30, 1, photo, items);

    [Fact]
    public void When_an_item_was_removed_Then_it_returns_to_its_place_with_its_amount()
    {
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100), new(Pigment.Id, 2));
        var after = before with { Items = [new(Mold.Id, 1), new(Pigment.Id, 2)] };

        var result = RecipeUndo.Revert(before, after, after, Find);

        Assert.Equal(before.Items, result.Items);
    }

    [Fact]
    public void When_something_was_added_since_Then_undo_keeps_it()
    {
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100), new(Pigment.Id, 2));
        var after = before with { Items = [new(Mold.Id, 1), new(Pigment.Id, 2)] };
        var current = after with { Items = [.. after.Items, new RecipeItemDto(Oil.Id, 5)] };

        var result = RecipeUndo.Revert(before, after, current, Find);

        Assert.Contains(result.Items, i => i.IngredientId == Oil.Id);
        Assert.Contains(result.Items, i => i.IngredientId == Base.Id);
    }

    [Fact]
    public void When_a_single_item_was_replaced_Then_undo_restores_the_old_item_and_the_weight_it_overwrote()
    {
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100));
        var after = Recipe(80, null, new(Mold2.Id, 1), new(Base.Id, 80)) with { Id = before.Id };

        var result = RecipeUndo.Revert(before, after, after, Find);

        Assert.Equal(100, result.Weight);
        Assert.Contains(result.Items, i => i == new RecipeItemDto(Mold.Id, 1));
        Assert.Contains(result.Items, i => i == new RecipeItemDto(Base.Id, 100));
        Assert.DoesNotContain(result.Items, i => i.IngredientId == Mold2.Id);
    }

    [Fact]
    public void When_the_amount_was_edited_after_the_action_Then_undo_leaves_that_amount_and_weight()
    {
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100));
        var after = Recipe(80, null, new(Mold2.Id, 1), new(Base.Id, 80)) with { Id = before.Id };
        var current = after with { Weight = 90, Items = [new(Mold2.Id, 1), new RecipeItemDto(Base.Id, 90)] };

        var result = RecipeUndo.Revert(before, after, current, Find);

        Assert.Equal(90, result.Weight);
        Assert.Contains(result.Items, i => i == new RecipeItemDto(Base.Id, 90));
    }

    [Fact]
    public void When_the_photo_was_replaced_Then_undo_restores_the_old_one_unless_it_changed_again()
    {
        var before = Recipe(100, "/images/a.jpg", new(Mold.Id, 1), new(Base.Id, 100));
        var after = before with { PhotoUrl = "/images/b.jpg" };

        Assert.Equal("/images/a.jpg", RecipeUndo.Revert(before, after, after, Find).PhotoUrl);
        var changed = after with { PhotoUrl = "/images/c.jpg" };
        Assert.Equal("/images/c.jpg", RecipeUndo.Revert(before, after, changed, Find).PhotoUrl);
    }

    [Fact]
    public void When_the_result_would_be_invalid_Then_the_current_recipe_is_kept()
    {
        // The old mold returns next to the one that was put in since: two molds are not allowed.
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100));
        var after = before with { Items = [new(Base.Id, 100)] };
        var current = after with { Items = [new(Mold2.Id, 1), new RecipeItemDto(Base.Id, 100)] };

        Assert.Equal(current, RecipeUndo.Revert(before, after, current, Find));
    }

    [Fact]
    public void When_a_voice_draft_changed_name_description_and_time_Then_undo_restores_them()
    {
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100)) with { Name = "Old", Description = "d", TimeMinutes = 30 };
        var after = before with { Name = "New", Description = "d\ndictated", TimeMinutes = 45 };

        var result = RecipeUndo.Revert(before, after, after, Find);

        Assert.Equal("Old", result.Name);
        Assert.Equal("d", result.Description);
        Assert.Equal(30, result.TimeMinutes);
    }

    [Fact]
    public void When_the_name_was_edited_after_the_voice_draft_Then_undo_keeps_that_name()
    {
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100)) with { Name = "Old", TimeMinutes = 30 };
        var after = before with { Name = "New", TimeMinutes = 45 };
        var current = after with { Name = "Mine" };

        var result = RecipeUndo.Revert(before, after, current, Find);

        Assert.Equal("Mine", result.Name);
        Assert.Equal(30, result.TimeMinutes);
    }

    [Fact]
    public void When_the_replacing_base_was_nudged_Then_undo_still_swaps_back_the_old_base()
    {
        var base2 = Ing(CategoryKey.SoapBase, MeasureUnit.Gram);
        var find = Lookup(Mold, Base, base2);
        var before = Recipe(100, null, new(Mold.Id, 1), new(Base.Id, 100));
        var after = before with { Items = [new(Mold.Id, 1), new(base2.Id, 100)] };
        var current = after with { Items = [new(Mold.Id, 1), new(base2.Id, 105)] };

        var result = RecipeUndo.Revert(before, after, current, find);

        Assert.Contains(result.Items, i => i == new RecipeItemDto(Base.Id, 100));
        Assert.DoesNotContain(result.Items, i => i.IngredientId == base2.Id);
    }
}
