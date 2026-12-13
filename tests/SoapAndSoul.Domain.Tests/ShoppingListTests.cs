using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class ShoppingListTests
{
    private static IngredientDto Out(CategoryKey cat, string name) =>
        Ing(cat, Categories.Definition(cat)!.DefaultUnit) with { Name = name, InStock = false };

    /// <summary>A recipe of the first line that uses the first item's category.</summary>
    private static RecipeDto Recipe(string name, bool draft, params IngredientDto[] items) =>
        RecipeOf(Categories.LinesOf(items[0].Category)[0], name, draft, items);

    private static RecipeDto RecipeOf(CosmeticLine line, string name, bool draft, params IngredientDto[] items) =>
        new(Guid.NewGuid(), line, name, "", 0, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))], IsDraft: draft);

    [Fact]
    public void When_ingredients_are_out_of_stock_Then_recipe_needs_are_listed_apart_from_draft_only_needs()
    {
        var box = Out(CategoryKey.Packaging, "Коробка");
        var mica = Out(CategoryKey.Pigment, "Слюда");
        var reference = Out(CategoryKey.Pigment, "Ніде не використано");
        var owned = Ing(CategoryKey.SoapBase, MeasureUnit.Gram) with { Name = "Основа" };
        var recipes = new[]
        {
            Recipe("Лавандове", draft: false, owned, box),
            Recipe("Ромашка", draft: false, box),
            Recipe("Спроба", draft: true, mica, box),
        };

        var list = ShoppingList.Build([box, mica, reference, owned], recipes);

        var forRecipes = Assert.Single(list.ForRecipes);
        Assert.Equal(box, forRecipes.Ingredient);
        Assert.Equal(["Лавандове", "Ромашка", "Спроба"], forRecipes.UsedIn);
        Assert.Equal(mica, Assert.Single(list.DraftsOnly).Ingredient);
        Assert.Equal(1, list.Count); // drafts do not add to the badge
    }

    [Fact]
    public void When_the_list_is_built_Then_it_is_sorted_by_line_then_category_order_then_name()
    {
        var bottle = Out(CategoryKey.Bottle, "Флакон");
        var pigmentB = Out(CategoryKey.Pigment, "Барвник");
        var pigmentA = Out(CategoryKey.Pigment, "Азур");
        var mold = Out(CategoryKey.Mold, "Форма");
        var wick = Out(CategoryKey.Wick, "Ґніт");
        var recipes = new[] { Recipe("Мило", false, pigmentB, pigmentA, mold), Recipe("Парфум", false, bottle), Recipe("Свічка", false, wick) };

        var list = ShoppingList.Build([bottle, pigmentB, pigmentA, mold, wick], recipes);

        Assert.Equal(["Ґніт", "Форма", "Азур", "Барвник", "Флакон"], list.ForRecipes.Select(i => i.Ingredient.Name));
    }

    [Fact]
    public void When_everything_is_in_stock_Then_the_list_is_empty()
    {
        var owned = Ing(CategoryKey.Pigment, MeasureUnit.Drop);

        var list = ShoppingList.Build([owned], [Recipe("Мило", false, owned)]);

        Assert.True(list.IsEmpty);
        Assert.Equal(0, list.Count);
    }

    [Fact]
    public void When_a_recipe_has_out_of_stock_items_Then_they_keep_the_recipe_order()
    {
        var box = Out(CategoryKey.Packaging, "Коробка");
        var mica = Out(CategoryKey.Pigment, "Слюда");
        var owned = Ing(CategoryKey.SoapBase, MeasureUnit.Gram);

        var missing = ShoppingList.OutOfStock(Recipe("Мило", false, box, owned, mica), Lookup(box, mica, owned));

        Assert.Equal([box, mica], missing);
    }

    [Fact]
    public void When_a_shared_ingredient_is_used_by_recipes_of_two_lines_Then_it_is_one_row_naming_both_recipes()
    {
        var fragrance = Out(CategoryKey.Fragrance, "Лаванда");
        var recipes = new[] { RecipeOf(CosmeticLine.Perfume, "Парфум", false, fragrance), RecipeOf(CosmeticLine.Soap, "Мило", false, fragrance) };

        var list = ShoppingList.Build([fragrance], recipes);

        var row = Assert.Single(list.ForRecipes);
        Assert.Equal(["Мило", "Парфум"], row.UsedIn);
    }

    [Fact]
    public void When_a_shared_ingredient_is_used_in_soap_and_perfume_Then_it_sorts_with_the_first_line_in_display_order()
    {
        var bottle = Out(CategoryKey.Bottle, "Флакон");
        var fragrance = Out(CategoryKey.Fragrance, "Лаванда");
        var recipes = new[] { RecipeOf(CosmeticLine.Perfume, "Парфум", false, bottle, fragrance), RecipeOf(CosmeticLine.Soap, "Мило", false, fragrance) };

        var list = ShoppingList.Build([bottle, fragrance], recipes);

        Assert.Equal(["Лаванда", "Флакон"], list.ForRecipes.Select(i => i.Ingredient.Name));
    }
}
