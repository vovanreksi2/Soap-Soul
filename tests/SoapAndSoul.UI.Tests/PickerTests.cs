using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>The ingredient picker: photo cards, footer, long lists and the checkbox keyboard.</summary>
public class PickerTests(AppFixture app) : UiTest(app)
{
    private async Task<ILocator> OpenPickerAsync(RecipeDto recipe, string category, int width = 390, int height = 844)
    {
        await Page.SetViewportSizeAsync(width, height);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".slot-empty", new() { HasText = category }).ClickAsync();
        return Dialog(category);
    }

    [Fact]
    public async Task When_items_are_selected_Then_the_footer_counts_this_category_and_warns_about_missing_stock()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма")));
        var owned = await Api.SaveAsync(Pigment(Unique("Охра")));
        var gone = await Api.SaveAsync(Pigment(Unique("Скінчився")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Підвал"), new RecipeItemDto(mold.Id, 1),
            new RecipeItemDto(owned.Id, 3), new RecipeItemDto(gone.Id, 3)));
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".slots .item", new() { HasText = owned.Name }).Locator(".item-main").ClickAsync();
        var picker = Dialog("Барвник");

        await Expect(picker.Locator(".pick-count")).ToHaveTextAsync("Обрано: 2");
        await Expect(picker.Locator(".pick-names")).ToContainTextAsync(owned.Name);
        await Expect(picker.Locator(".pick-warn")).ToHaveTextAsync($"Немає в наявності: {gone.Name}.");
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "Готово" })).ToHaveCountAsync(1);
        var footer = (await picker.Locator(".pick-foot").BoundingBoxAsync())!;
        var body = (await picker.Locator(".sheet-body").BoundingBoxAsync())!;
        Assert.True(footer.Y >= body.Y + body.Height - 1, "The footer sits outside the scroll area.");

        await picker.Locator(".pick", new() { HasText = owned.Name }).ClickAsync();
        await Expect(picker.Locator(".pick-count")).ToHaveTextAsync("Обрано: 1");
        await Expect(picker.Locator(".pick-warn")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_catalog_tab_is_open_Then_items_in_stock_are_marked()
    {
        var owned = await Api.SaveAsync(Pigment(Unique("Свій")));
        var reference = await Api.SaveAsync(Pigment(Unique("Довідковий")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Мітка")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");

        await picker.GetByRole(AriaRole.Tab, new() { Name = "Довідник" }).ClickAsync();
        await Expect(picker.Locator(".pick", new() { HasText = owned.Name }).Locator(".pick-stock")).ToHaveTextAsync("В наявності");
        await Expect(picker.Locator(".pick", new() { HasText = reference.Name })).ToBeVisibleAsync();
        await Expect(picker.Locator(".pick", new() { HasText = reference.Name }).Locator(".pick-stock")).ToHaveCountAsync(0);
        var tab = (await picker.GetByRole(AriaRole.Tab, new() { Name = "Довідник" }).BoundingBoxAsync())!;
        Assert.True(tab.Height >= 44, $"The tab is {tab.Height} px high.");
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(820, 1180)]
    [InlineData(1280, 800)]
    public async Task When_the_stock_button_is_tapped_Then_the_ingredient_is_marked_and_the_card_is_not_picked(int width, int height)
    {
        var reference = await Api.SaveAsync(Pigment(Unique("Довідка")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Наявність")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник", width, height);

        await picker.GetByRole(AriaRole.Tab, new() { Name = "Довідник" }).ClickAsync();
        var card = picker.Locator(".pick", new() { HasText = reference.Name });
        var button = card.GetByRole(AriaRole.Button, new() { Name = "В наявності" });
        var box = (await button.BoundingBoxAsync())!;
        Assert.True(box.Width >= 40 && box.Height >= 40, $"The button is {box.Width}x{box.Height} px.");

        await button.ClickAsync();
        await Expect(button).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(card.Locator(".pick-stock")).ToHaveTextAsync("В наявності");
        await Expect(picker.Locator(".pick-count")).ToHaveTextAsync("Обрано: 0");

        await button.ClickAsync();
        await Expect(button).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(card.Locator(".pick-stock")).ToHaveCountAsync(0);
        // Leaving «В наявності» means «Треба замовити», not the reference it came from.
        await WaitAsync(async () => (await SavedIngredientAsync(reference)) is { InStock: false, ToOrder: true }, "The ingredient was not put to order.");
    }

    [Fact]
    public async Task When_the_list_is_long_Then_60_show_first_and_show_more_adds_the_next_page()
    {
        var prefix = Unique("Лімітна");
        for (var i = 0; i < 125; i++) await Api.SaveAsync(Fragrance(name: $"{prefix} {i:000}"));
        var recipe = await Api.SaveAsync(Recipe(Unique("Довгий")) with { Weight = 0 });
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".chips-add .chip-add", new() { HasText = "Запашка" }).ClickAsync();
        var picker = Dialog("Запашка");
        await picker.GetByRole(AriaRole.Tab, new() { Name = "Довідник" }).ClickAsync();
        var cards = picker.Locator(".pick");

        await Expect(cards).ToHaveCountAsync(60);
        await picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();
        await Expect(cards).ToHaveCountAsync(120);

        await picker.GetByRole(AriaRole.Tab, new() { Name = "В наявності" }).ClickAsync();
        await picker.GetByRole(AriaRole.Tab, new() { Name = "Довідник" }).ClickAsync();
        await Expect(cards).ToHaveCountAsync(60);

        // A new query starts again from the first page; a narrow query needs no «Показати ще».
        await picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();
        await Expect(cards).ToHaveCountAsync(120);
        var search = picker.GetByPlaceholder("Пошук");
        await search.FillAsync(prefix);
        await Expect(cards).ToHaveCountAsync(60);
        await search.FillAsync($"{prefix} 124");
        await Expect(picker.Locator(".pick", new() { HasText = $"{prefix} 124" })).ToHaveCountAsync(1);
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_the_checkbox_is_focused_Then_space_and_enter_toggle_it_and_the_list_does_not_scroll()
    {
        var prefix = Unique("Клавіша");
        for (var i = 0; i < 20; i++) await Api.SaveAsync(Pigment($"{prefix} {i:00}"));
        var recipe = await Api.SaveAsync(Recipe(Unique("Клавіатура")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        var box = picker.GetByRole(AriaRole.Checkbox, new() { Name = $"{prefix} 00" });

        await box.FocusAsync();
        var scrollable = await picker.Locator(".sheet-body").EvaluateAsync<bool>("e => e.scrollHeight > e.clientHeight + 100");
        Assert.True(scrollable, "The list must be long enough to scroll.");
        var before = await picker.Locator(".sheet-body").EvaluateAsync<double>("e => e.scrollTop");
        await Page.Keyboard.PressAsync("Space");
        await Expect(box).ToHaveAttributeAsync("aria-checked", "true");
        await Page.Keyboard.PressAsync("Enter");
        await Expect(box).ToHaveAttributeAsync("aria-checked", "false");
        await Page.Keyboard.PressAsync("Space");
        await Expect(box).ToHaveAttributeAsync("aria-checked", "true");
        Assert.Equal(before, await picker.Locator(".sheet-body").EvaluateAsync<double>("e => e.scrollTop"));
    }

    [Fact]
    public async Task When_a_card_has_a_photo_Then_the_checkbox_name_is_the_ingredient_and_a_tap_on_the_photo_picks_it()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Назва")) with { PhotoUrl = "/icon-192.png" });
        var recipe = await Api.SaveAsync(Recipe(Unique("Ім’я")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        var card = picker.Locator(".pick", new() { HasText = pigment.Name });

        var name = await card.GetByRole(AriaRole.Checkbox).EvaluateAsync<string>("e => e.textContent.replace(/\\s+/g, ' ').trim()");
        Assert.StartsWith(pigment.Name, name);
        await Expect(card.GetByRole(AriaRole.Checkbox, new() { Name = "Збільшити" })).ToHaveCountAsync(0);
        await Expect(card.GetByRole(AriaRole.Checkbox, new() { Name = "Редагувати" })).ToHaveCountAsync(0);
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "Збільшити фото" })).ToHaveCountAsync(0);
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "Редагувати" })).ToHaveCountAsync(1);
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "В наявності" })).ToHaveCountAsync(1);
        Assert.Equal(0, await card.GetByRole(AriaRole.Checkbox).Locator("button").CountAsync());

        await card.ScrollIntoViewIfNeededAsync();
        var photo = (await card.Locator(".thumb").BoundingBoxAsync())!;
        await Page.Mouse.ClickAsync(photo.X + photo.Width / 2, photo.Y + photo.Height / 2);
        await Expect(card.GetByRole(AriaRole.Checkbox)).ToHaveAttributeAsync("aria-checked", "true");
        await Expect(Page.Locator(".viewer")).ToHaveCountAsync(0);

        await Page.Mouse.ClickAsync(photo.X + photo.Width / 2, photo.Y + photo.Height / 2);
        await Expect(card.GetByRole(AriaRole.Checkbox)).ToHaveAttributeAsync("aria-checked", "false");
    }

    [Theory]
    [InlineData(800, 4)]
    [InlineData(1280, 6)]
    public async Task When_on_a_tablet_Then_cards_form_a_grid(int width, int columns)
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Сітка")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник", width, width == 800 ? 1280 : 800);

        var count = await picker.Locator(".pick-list").EvaluateAsync<int>("e => getComputedStyle(e).gridTemplateColumns.split(' ').length");
        Assert.Equal(columns, count);
        var box = (await picker.BoundingBoxAsync())!;
        Assert.True(box.Width > (width == 800 ? 700 : 1100), $"The dialog is {box.Width} px wide.");
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(800, 1280)]
    [InlineData(1280, 800)]
    public async Task When_the_picker_opens_Then_new_ingredient_is_its_first_entry_and_the_size_of_a_card(int width, int height)
    {
        await Api.SaveAsync(Pigment(Unique("Поруч")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Новий першим")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник", width, height);

        await Expect(picker.Locator(".pick-list > *").First).ToHaveClassAsync("pick-add");
        await Page.EvaluateAsync("() => Promise.all(document.getAnimations().filter(a => a.effect?.getComputedTiming().endTime !== Infinity).map(a => a.finished))");
        var boxes = await picker.Locator(".pick-list").EvaluateAsync<double[]>(
            "list => [list.querySelector('.pick-add'), list.querySelector('.pick')].flatMap(e => { const r = e.getBoundingClientRect(); return [r.x, r.y, r.width, r.height]; })");
        var add = new { X = boxes[0], Y = boxes[1], Width = boxes[2], Height = boxes[3] };
        var card = new { X = boxes[4], Y = boxes[5], Width = boxes[6], Height = boxes[7] };
        Assert.True(Math.Abs(add.Width - card.Width) <= 1, $"«Новий інгредієнт» is {add.Width} px wide, a card {card.Width} px.");
        if (width < 720)
            Assert.True(add.Y + add.Height <= card.Y, "On a phone «Новий інгредієнт» is the row above the first card.");
        else
        {
            Assert.True(Math.Abs(add.Y - card.Y) <= 1 && add.X + add.Width <= card.X, "In the grid «Новий інгредієнт» is the first card of the first row.");
            Assert.True(Math.Abs(add.Height - card.Height) <= 1, $"«Новий інгредієнт» is {add.Height} px high, a card {card.Height} px.");
        }
    }

    [Fact]
    public async Task When_on_a_phone_Then_cards_are_rows_with_a_64px_photo()
    {
        await Api.SaveAsync(Pigment(Unique("Рядок")) with { PhotoUrl = "/icon-192.png" });
        var recipe = await Api.SaveAsync(Recipe(Unique("Телефон")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");

        var photo = (await picker.Locator(".pick .thumb").First.BoundingBoxAsync())!;
        Assert.Equal(64, photo.Width);
        Assert.Equal("flex", await picker.Locator(".pick-list").EvaluateAsync<string>("e => getComputedStyle(e).display"));
        await Expect(picker.Locator(".pick img").First).ToHaveAttributeAsync("loading", "lazy");
    }
}
