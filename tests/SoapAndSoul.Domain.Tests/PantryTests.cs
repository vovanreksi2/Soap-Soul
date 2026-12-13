using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class PantryTests
{
    private static IngredientDto Named(CategoryKey cat, string name, bool inStock) =>
        Ing(cat, Categories.Definition(cat)!.DefaultUnit) with { Name = name, InStock = inStock };

    private static RecipeDto Recipe(CosmeticLine line, bool draft, params IngredientDto[] items) =>
        new(Guid.NewGuid(), line, "Рецепт", "", 0, 0, 1, null, [.. items.Select(i => new RecipeItemDto(i.Id, 1))], IsDraft: draft);

    [Fact]
    public void When_ingredients_are_checked_Then_the_pantry_holds_what_is_in_stock_or_used_by_any_recipe()
    {
        var owned = Named(CategoryKey.Pigment, "Є", inStock: true);
        var needed = Named(CategoryKey.Pigment, "Потрібен", inStock: false);
        var draftOnly = Named(CategoryKey.Pigment, "Для чернетки", inStock: false);
        var reference = Named(CategoryKey.Pigment, "Довідник", inStock: false);
        var pantry = new Pantry([Recipe(CosmeticLine.Soap, false, needed), Recipe(CosmeticLine.Soap, true, draftOnly)]);

        var members = pantry.Members([owned, needed, draftOnly, reference], byNeed: true);

        Assert.Equal(["Потрібен", "Для чернетки", "Є"], members.Select(e => e.Ingredient.Name));
        Assert.Equal(["Довідник"], pantry.Others([owned, needed, draftOnly, reference]).Select(e => e.Ingredient.Name));
    }

    [Fact]
    public void When_the_order_is_by_need_Then_made_recipes_come_first_then_drafts_then_the_rest_by_name()
    {
        var madeB = Named(CategoryKey.Pigment, "Б", false);
        var madeA = Named(CategoryKey.Pigment, "А", false);
        var draft = Named(CategoryKey.Pigment, "Чернетка", false);
        var ownedUsed = Named(CategoryKey.Pigment, "Аа у рецепті", true);
        var owned = Named(CategoryKey.Pigment, "Бб є", true);
        var pantry = new Pantry([
            Recipe(CosmeticLine.Soap, false, madeB, madeA, ownedUsed),
            Recipe(CosmeticLine.Candle, true, draft),
        ]);

        var byNeed = pantry.Members([owned, ownedUsed, draft, madeB, madeA], byNeed: true);
        var byName = pantry.Members([owned, ownedUsed, draft, madeB, madeA], byNeed: false);

        Assert.Equal(["А", "Б", "Чернетка", "Аа у рецепті", "Бб є"], byNeed.Select(e => e.Ingredient.Name));
        Assert.Equal(["А", "Аа у рецепті", "Б", "Бб є", "Чернетка"], byName.Select(e => e.Ingredient.Name));
    }

    [Fact]
    public void When_an_ingredient_is_used_by_recipes_of_several_lines_Then_it_is_one_entry_counting_each_recipe_once()
    {
        var fragrance = Named(CategoryKey.Fragrance, "Лаванда", inStock: false);
        var soap = Recipe(CosmeticLine.Soap, false, fragrance);
        var perfume = Recipe(CosmeticLine.Perfume, true, fragrance);
        var pantry = new Pantry([soap, perfume, soap]);

        var entry = Assert.Single(pantry.Members([fragrance, fragrance], byNeed: true).DistinctBy(e => e.Ingredient.Id));

        Assert.Equal((2, 1), (entry.Recipes, entry.MadeRecipes));
        Assert.Equal(PantryRank.NeededByRecipes, entry.Rank);
    }

    [Fact]
    public void When_an_ingredient_is_not_in_stock_and_unused_Then_it_ranks_with_the_rest_and_is_not_in_the_pantry()
    {
        var entry = new Pantry([]).Entry(Named(CategoryKey.Pigment, "Нічий", inStock: false));

        Assert.Equal(PantryRank.Rest, entry.Rank);
        Assert.False(entry.InPantry);
    }
}
