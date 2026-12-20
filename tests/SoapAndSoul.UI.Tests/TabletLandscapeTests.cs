using System.Net.Http.Json;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>The recipe screen from 1024 px width: photo tiles, a fixed left column, only the ingredients scroll.</summary>
public class TabletLandscapeTests(AppFixture app) : UiTest(app)
{
    private ILocator Item(string name) => Page.Locator(".slots .item", new() { HasText = name });

    private async Task<(IngredientDto Mold, IngredientDto Base, List<IngredientDto> Pigments, RecipeDto Recipe)> RecipeAsync(int pigments, string? description = null)
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 110) with { PhotoUrl = "/icon-192.png" });
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var colours = new List<IngredientDto>();
        for (var i = 0; i < pigments; i++)
            colours.Add(await Api.SaveAsync(Pigment(Unique($"Відтінок {i:00}")) with { PhotoUrl = "/icon-192.png" }));
        var items = new[] { new RecipeItemDto(mold.Id, 1), new RecipeItemDto(soapBase.Id, 110) }
            .Concat(colours.Select(c => new RecipeItemDto(c.Id, 3))).ToArray();
        var recipe = await Api.SaveAsync(Recipe(Unique("Альбом"), items) with { Description = description ?? "" });
        return (mold, soapBase, colours, recipe);
    }

    private async Task OpenLandscapeAsync(RecipeDto recipe, int width = 1280, int height = 800)
    {
        await Page.SetViewportSizeAsync(width, height);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Expect(Page.Locator(".title-btn")).ToHaveTextAsync(recipe.Name);
    }

    [Fact]
    public async Task When_the_ingredients_are_scrolled_Then_the_left_column_and_the_page_stay_put()
    {
        var (_, _, _, recipe) = await RecipeAsync(pigments: 14);
        await OpenLandscapeAsync(recipe);

        var info = Page.Locator(".recipe-info");
        var before = (await info.BoundingBoxAsync())!;
        var parts = await Page.Locator(".recipe-parts").EvaluateAsync<int[]>("e => { e.scrollTop = 600; return [e.scrollTop, e.scrollHeight, e.clientHeight]; }");
        var after = (await info.BoundingBoxAsync())!;

        Assert.True(parts[0] > 0 && parts[1] > parts[2], "The ingredients column should scroll.");
        Assert.Equal(before.Y, after.Y);
        var page = await Page.Locator(".recipe-scroll").EvaluateAsync<int[]>("e => [e.scrollTop, e.scrollHeight, e.clientHeight]");
        Assert.Equal(0, page[0]);
        Assert.True(page[1] <= page[2] + 1, "The page must not scroll.");
        Assert.Equal(0, await Page.EvaluateAsync<int>("document.documentElement.scrollTop"));
    }

    [Fact]
    public async Task When_the_description_is_long_Then_the_left_column_scrolls_on_its_own()
    {
        var (_, _, _, recipe) = await RecipeAsync(pigments: 1, description: string.Join("\n", Enumerable.Range(0, 60).Select(i => $"Рядок {i}")));
        await OpenLandscapeAsync(recipe);

        var info = await Page.Locator(".recipe-info").EvaluateAsync<int[]>("e => [e.scrollHeight, e.clientHeight]");
        Assert.True(info[0] > info[1], "The left column should scroll when it does not fit.");
        var page = await Page.Locator(".recipe-scroll").EvaluateAsync<int[]>("e => [e.scrollHeight, e.clientHeight]");
        Assert.True(page[0] <= page[1] + 1, "The page must not scroll.");
    }

    [Fact]
    public async Task When_in_landscape_Then_tiles_follow_category_order_without_headings_and_only_single_categories_have_a_badge()
    {
        var (mold, soapBase, pigments, recipe) = await RecipeAsync(pigments: 1);
        await OpenLandscapeAsync(recipe);

        var boxes = new List<LocatorBoundingBoxResult>();
        foreach (var name in new[] { mold.Name, soapBase.Name, pigments[0].Name })
            boxes.Add((await Item(name).BoundingBoxAsync())!);
        Assert.True(boxes[0].X < boxes[1].X && boxes[1].X < boxes[2].X && boxes.All(b => b.Y == boxes[0].Y), "Tiles go left to right in category order.");
        Assert.True(boxes.All(b => b.Width > 150 && b.Height > 200), "An item is a photo tile.");

        await Expect(Page.Locator(".item .cat-label").First).ToBeHiddenAsync();
        await Expect(Item(mold.Name).Locator(".tile-swap")).ToBeVisibleAsync();
        await Expect(Item(soapBase.Name).Locator(".tile-swap")).ToBeVisibleAsync();
        await Expect(Item(pigments[0].Name).Locator(".tile-swap")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".slot-empty .label").First).ToBeVisibleAsync(); // dashed tiles for the other required categories
        await Expect(Page.GetByText("Обов’язков")).ToHaveCountAsync(0);

        var swap = (await Item(mold.Name).Locator(".tile-swap").BoundingBoxAsync())!;
        Assert.True(swap.Width >= 44 && swap.Height >= 44, $"The badge hit area is {swap.Width}×{swap.Height}.");
    }

    [Fact]
    public async Task When_an_optional_ingredient_was_added_before_required_ones_Then_its_tile_comes_after_them()
    {
        var jar = await Api.SaveAsync(Container(Unique("Склянка")));
        var decor = await Api.SaveAsync(CandleItem(CategoryKey.Decor, Unique("Сухоцвіти"), MeasureUnit.Gram));
        var wick = await Api.SaveAsync(CandleItem(CategoryKey.Wick, Unique("Ґніт"), MeasureUnit.Piece));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var scent = await Api.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Запашка"), MeasureUnit.Gram, 14));
        var label = await Api.SaveAsync(CandleItem(CategoryKey.Packaging, Unique("Етикетка"), MeasureUnit.Piece));
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Порядок"), new RecipeItemDto(jar.Id, 1), new RecipeItemDto(decor.Id, 1),
            new RecipeItemDto(wick.Id, 1), new RecipeItemDto(wax.Id, 170), new RecipeItemDto(scent.Id, 14), new RecipeItemDto(label.Id, 1)));
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenAsync($"/candle/recipes/{recipe.Id}");
        await Expect(Page.Locator(".title-btn")).ToHaveTextAsync(recipe.Name);

        var tiles = new List<(string Name, LocatorBoundingBoxResult Box)>();
        foreach (var ingredient in new[] { decor, jar, wick, wax, scent, label })
            tiles.Add((ingredient.Name, (await Item(ingredient.Name).BoundingBoxAsync())!));
        var reading = tiles.OrderBy(t => Math.Round(t.Box.Y)).ThenBy(t => t.Box.X).Select(t => t.Name).ToList();

        string[] expected = [jar.Name, wick.Name, wax.Name, scent.Name, label.Name, decor.Name];
        Assert.Equal(expected, reading);
    }

    [Fact]
    public async Task When_in_landscape_Then_the_more_button_exists_but_is_hidden_and_a_chip_adds_it()
    {
        var (_, _, pigments, recipe) = await RecipeAsync(pigments: 1);
        await OpenLandscapeAsync(recipe);

        var more = Page.Locator(".slot .add-more", new() { HasText = "Ще" });
        Assert.True(await more.CountAsync() >= 1, "The «Ще …» button must be in the DOM for the hidden check to mean anything.");
        await Expect(more.First).ToBeHiddenAsync();
        var chips = Page.Locator(".chips-add .chip-add");
        await Expect(chips).ToHaveCountAsync(7); // the soap categories that take several: pigment … additional materials, packaging, consumables
        await Expect(Page.Locator(".chips-add .extras-label")).ToHaveTextAsync("Додати");
        await Expect(Page.Locator(".chips-add .swap, .extras .swap")).ToHaveCountAsync(0); // ⇄ is only «Замінити» on single items

        await chips.Filter(new() { HasText = "Барвник" }).ClickAsync();
        await Expect(Dialog("Барвник")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_a_tile_photo_or_name_is_tapped_Then_the_photo_zooms_or_the_picker_opens()
    {
        var (_, _, pigments, recipe) = await RecipeAsync(pigments: 1);
        await OpenLandscapeAsync(recipe);
        var tile = Item(pigments[0].Name);

        await tile.Locator(".tile-photo .zoom").ClickAsync();
        var viewer = Dialog(pigments[0].Name);
        await Expect(viewer).ToBeVisibleAsync();
        await Expect(Dialog("Барвник")).ToHaveCountAsync(0);
        await viewer.ClickAsync();
        await Expect(viewer).ToHaveCountAsync(0);

        await tile.Locator(".item-main").ClickAsync();
        await Expect(Dialog("Барвник")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_swap_badge_is_used_Then_a_single_pick_replaces_and_closes_the_picker()
    {
        var (_, soapBase, _, recipe) = await RecipeAsync(pigments: 0);
        var other = await Api.SaveAsync(SoapBase(Unique("Інша основа")));
        await OpenLandscapeAsync(recipe);

        await Item(soapBase.Name).Locator(".tile-swap").ClickAsync();
        await Dialog("Основа").Locator(".pf-item", new() { HasText = other.Name }).ClickAsync();

        await Expect(Dialog("Основа")).ToHaveCountAsync(0);
        await Expect(Item(other.Name)).ToBeVisibleAsync();
        await Expect(Item(soapBase.Name)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_in_landscape_Then_remove_is_44px_and_the_stepper_buttons_are_48px()
    {
        var (_, _, pigments, recipe) = await RecipeAsync(pigments: 1);
        await OpenLandscapeAsync(recipe);
        var tile = Item(pigments[0].Name);

        var remove = (await tile.GetByRole(AriaRole.Button, new() { Name = "Прибрати" }).BoundingBoxAsync())!;
        Assert.True(remove.Width >= 44 && remove.Height >= 44, $"«Прибрати» is {remove.Width}×{remove.Height}.");
        foreach (var name in new[] { "Менше", "Більше" })
        {
            var box = (await tile.GetByRole(AriaRole.Button, new() { Name = name }).BoundingBoxAsync())!;
            Assert.True(box.Width >= 48 && box.Height >= 48, $"«{name}» is {box.Width}×{box.Height}.");
        }
    }

    [Fact]
    public async Task When_an_ingredient_is_out_of_stock_Then_its_tile_says_so()
    {
        var gone = await Api.SaveAsync(Pigment(Unique("Закінчився")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Немає"), new RecipeItemDto(gone.Id, 3)));
        await OpenLandscapeAsync(recipe);

        await Expect(Item(gone.Name).Locator(".tile-flag")).ToHaveTextAsync("Немає");
    }

    [Fact]
    public async Task When_a_tile_has_no_photo_Then_tapping_its_placeholder_opens_the_picker_and_the_flag_lets_taps_through()
    {
        var gone = await Api.SaveAsync(Pigment(Unique("Без фото")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Заглушка"), new RecipeItemDto(gone.Id, 3)));
        await OpenLandscapeAsync(recipe);

        Assert.Equal("none", await Item(gone.Name).Locator(".tile-flag").EvaluateAsync<string>("e => getComputedStyle(e).pointerEvents"));
        await Item(gone.Name).Locator(".tile-photo .thumb").ClickAsync(new() { Position = new() { X = 20, Y = 12 } });
        await Expect(Dialog("Барвник")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_line_is_perfume_Then_the_bottle_shows_its_volume_and_the_chips_are_fragrance_and_consumables()
    {
        var bottle = await Api.SaveAsync(Bottle(Unique("Флакон"), volume: 30));
        var perfumeBase = await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.PerfumeBase,
            Unique("Спирт"), MeasureUnit.Milliliter, 10, Packs(100, 500), null, 1, null));
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Аромат"),
            new RecipeItemDto(bottle.Id, 1), new RecipeItemDto(perfumeBase.Id, 30)));
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenAsync($"/perfume/recipes/{recipe.Id}");

        var pill = Page.Locator(".item", new() { HasText = bottle.Name }).Locator(".item-fixed");
        await Expect(pill).ToBeVisibleAsync();
        await Expect(pill).ToContainTextAsync("30 мл");
        await Expect(Page.Locator(".chips-add .chip-add")).ToHaveCountAsync(2);
        await Expect(Page.Locator(".chips-add .chip-add").First).ToContainTextAsync("Запашка");
        await Expect(Page.Locator(".chips-add .chip-add").Last).ToContainTextAsync("Витратні матеріали");
    }

    [Fact]
    public async Task When_the_tablet_is_rotated_Then_an_open_picker_and_a_typed_amount_survive()
    {
        var (_, _, pigments, recipe) = await RecipeAsync(pigments: 1);
        var word = Unique("Пошук");
        await OpenLandscapeAsync(recipe, 800, 1280);

        var amount = Item(pigments[0].Name).GetByLabel($"Кількість: {pigments[0].Name}");
        await amount.ClickAsync();
        await Dialog($"Кількість: {pigments[0].Name}").GetByLabel("Кількість", new() { Exact = true }).FillAsync("7");
        await Dialog($"Кількість: {pigments[0].Name}").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();
        await Item(pigments[0].Name).Locator(".item-main").ClickAsync();
        var picker = Dialog("Барвник");
        await picker.GetByPlaceholder("Пошук").FillAsync(word);

        await Page.SetViewportSizeAsync(1280, 800);

        await Expect(picker).ToBeVisibleAsync();
        await Expect(picker.GetByPlaceholder("Пошук")).ToHaveValueAsync(word);
        await picker.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();
        await Expect(amount).ToContainTextAsync("7");
        await SavedRecipeAsync(recipe.Id, r => r.Items.Any(i => i.IngredientId == pigments[0].Id && i.Amount == 7));
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(800, 1280)]
    public async Task When_below_1024px_Then_the_recipe_screen_keeps_its_rows(int width, int height)
    {
        var (_, _, pigments, recipe) = await RecipeAsync(pigments: 1);
        await OpenLandscapeAsync(recipe, width, height);

        // The photo is 56 px (64 px on a tablet) and the tile parts stay hidden.
        var photo = (await Item(pigments[0].Name).Locator(".tile-photo").BoundingBoxAsync())!;
        Assert.Equal(width < 720 ? 56 : 64, photo.Width);
        await Expect(Item(pigments[0].Name).Locator(".tile-swap")).ToBeHiddenAsync();
        await Expect(Page.Locator(".chips-add")).ToBeHiddenAsync();
        await Expect(Item(pigments[0].Name).Locator(".cat-label")).ToBeVisibleAsync();
        var scroll = await Page.Locator(".recipe-scroll").EvaluateAsync<string>("e => getComputedStyle(e).overflowY");
        Assert.Equal("auto", scroll);
    }
}
