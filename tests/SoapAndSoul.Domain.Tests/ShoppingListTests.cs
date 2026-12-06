using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class ShoppingListTests
{
    private static IngredientDto Out(CategoryKey cat, string name, CosmeticLine line = CosmeticLine.Soap) =>
        Ing(cat, Categories.Get(line, cat).DefaultUnit, line: line) with { Name = name, InStock = false };

    private static RecipeDto Recipe(string name, bool draft, params IngredientDto[] items) =>
        new(Guid.NewGuid(), items.Length > 0 ? items[0].Line : CosmeticLine.Soap, name, "", 0, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))], IsDraft: draft);

    [Fact]
    public void Lists_what_recipes_need_and_splits_off_what_only_drafts_need()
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
    public void Sorted_by_line_then_category_order_then_name()
    {
        var bottle = Out(CategoryKey.Bottle, "Флакон", CosmeticLine.Perfume);
        var pigmentB = Out(CategoryKey.Pigment, "Барвник");
        var pigmentA = Out(CategoryKey.Pigment, "Азур");
        var mold = Out(CategoryKey.Mold, "Форма");
        var recipes = new[] { Recipe("Мило", false, pigmentB, pigmentA, mold), Recipe("Парфум", false, bottle) };

        var list = ShoppingList.Build([bottle, pigmentB, pigmentA, mold], recipes);

        Assert.Equal(["Форма", "Азур", "Барвник", "Флакон"], list.ForRecipes.Select(i => i.Ingredient.Name));
    }

    [Fact]
    public void Empty_when_everything_is_in_stock()
    {
        var owned = Ing(CategoryKey.Pigment, MeasureUnit.Drop);

        var list = ShoppingList.Build([owned], [Recipe("Мило", false, owned)]);

        Assert.True(list.IsEmpty);
        Assert.Equal(0, list.Count);
    }

    [Fact]
    public void Out_of_stock_items_of_a_recipe_keep_the_recipe_order()
    {
        var box = Out(CategoryKey.Packaging, "Коробка");
        var mica = Out(CategoryKey.Pigment, "Слюда");
        var owned = Ing(CategoryKey.SoapBase, MeasureUnit.Gram);

        var missing = ShoppingList.OutOfStock(Recipe("Мило", false, box, owned, mica), Lookup(box, mica, owned));

        Assert.Equal([box, mica], missing);
    }
}
