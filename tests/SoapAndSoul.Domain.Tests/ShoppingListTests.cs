using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class ShoppingListTests
{
    private static IngredientDto Out(CategoryKey cat, string name) =>
        Ing(cat, Categories.Definition(cat)!.DefaultUnit) with { Name = name, InStock = false };

    private static RecipeDto Recipe(string name, params IngredientDto[] items) =>
        new(Guid.NewGuid(), Categories.LinesOf(items[0].Category)[0], name, "", 0, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

    [Fact]
    public void When_a_recipe_has_out_of_stock_items_Then_they_keep_the_recipe_order()
    {
        var box = Out(CategoryKey.Packaging, "Коробка");
        var mica = Out(CategoryKey.Pigment, "Слюда");
        var owned = Ing(CategoryKey.SoapBase, MeasureUnit.Gram);

        var missing = ShoppingList.OutOfStock(Recipe("Мило", box, owned, mica), Lookup(box, mica, owned));

        Assert.Equal([box, mica], missing);
    }

    [Fact]
    public void When_an_ingredient_is_to_order_Then_the_recipe_still_lacks_it()
    {
        var box = Out(CategoryKey.Packaging, "Коробка") with { ToOrder = true };

        Assert.Equal([box], ShoppingList.OutOfStock(Recipe("Мило", box), Lookup(box)));
    }
}
