using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>The ingredient picker: the groups, rows and pills of «Комора», the footer, long lists and the checkbox keyboard.</summary>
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

        await picker.Locator(".pf-item", new() { HasText = owned.Name }).ClickAsync();
        await Expect(picker.Locator(".pick-count")).ToHaveTextAsync("Обрано: 1");
        await Expect(picker.Locator(".pick-warn")).ToBeVisibleAsync();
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
        var card = picker.Locator(".pf-item", new() { HasText = pigment.Name });

        var name = await card.GetByRole(AriaRole.Checkbox).EvaluateAsync<string>("e => e.textContent.replace(/\\s+/g, ' ').trim()");
        Assert.StartsWith(pigment.Name, name);
        await Expect(card.GetByRole(AriaRole.Checkbox, new() { Name = "Збільшити" })).ToHaveCountAsync(0);
        await Expect(card.GetByRole(AriaRole.Checkbox, new() { Name = "Редагувати" })).ToHaveCountAsync(0);
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "Збільшити фото" })).ToHaveCountAsync(0);
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "Редагувати" })).ToHaveCountAsync(1);
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true })).ToHaveCountAsync(1);
        Assert.Equal(0, await card.GetByRole(AriaRole.Checkbox).Locator("button").CountAsync());

        await card.ScrollIntoViewIfNeededAsync();
        var photo = (await card.Locator(".thumb").BoundingBoxAsync())!;
        await Page.Mouse.ClickAsync(photo.X + photo.Width / 2, photo.Y + photo.Height / 2);
        await Expect(card.GetByRole(AriaRole.Checkbox)).ToHaveAttributeAsync("aria-checked", "true");
        await Expect(Page.Locator(".viewer")).ToHaveCountAsync(0);

        await Page.Mouse.ClickAsync(photo.X + photo.Width / 2, photo.Y + photo.Height / 2);
        await Expect(card.GetByRole(AriaRole.Checkbox)).ToHaveAttributeAsync("aria-checked", "false");
    }

    [Fact]
    public async Task When_the_picker_opens_Then_the_groups_are_in_stock_to_order_orderable_with_counts_and_no_tabs()
    {
        var mark = Unique("Групи");
        var owned = await Api.SaveAsync(Pigment("А " + mark));
        var ordered = await Api.SaveAsync(Pigment("Б " + mark) with { InStock = false, ToOrder = true });
        var orderable = await Api.SaveAsync(Pigment("В " + mark) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Групи")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(mark);

        await Expect(picker.GetByRole(AriaRole.Tab)).ToHaveCountAsync(0);
        await Expect(picker.Locator(".pf-group")).ToHaveTextAsync(["В наявності · 1", "Треба замовити · 1", "Можна замовити · 1"]);
        await Expect(picker.Locator(".pf-item .pf-name")).ToHaveTextAsync([owned.Name, ordered.Name, orderable.Name]);
        await Expect(picker.Locator(".pf-group").Nth(0)).ToHaveAttributeAsync("data-group", "instock");
        await Expect(picker.Locator("[class*='pick-list'], .pick, .pick-add")).ToHaveCountAsync(0); // the old markup is gone

        // A group with nothing in it is not drawn, and nothing found says so.
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(owned.Name);
        await Expect(picker.Locator(".pf-group")).ToHaveTextAsync(["В наявності · 1"]);
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync("ящкпдлжєфв");
        await Expect(picker.Locator(".empty-note")).ToHaveTextAsync("Нічого не знайдено за «ящкпдлжєфв».");
    }

    [Fact]
    public async Task When_a_name_has_a_typo_Then_the_search_still_finds_it()
    {
        var name = Unique("Бузкова пудра");
        var pigment = await Api.SaveAsync(Pigment(name) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Помилка")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");

        await picker.GetByPlaceholder("Пошук за назвою").FillAsync("бузкрва");
        await Expect(picker.Locator(".pf-item", new() { HasText = pigment.Name })).ToHaveCountAsync(1);
        await picker.GetByRole(AriaRole.Button, new() { Name = "Очистити пошук" }).ClickAsync();
        await Expect(picker.GetByPlaceholder("Пошук за назвою")).ToHaveValueAsync("");
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(820, 1180)]
    [InlineData(1280, 800)]
    public async Task When_the_pill_is_tapped_Then_the_stock_changes_with_a_toast_and_the_row_is_not_picked(int width, int height)
    {
        var reference = await Api.SaveAsync(Pigment(Unique("Довідка")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Наявність")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник", width, height);
        var row = picker.Locator(".pf-item", new() { HasText = reference.Name });
        var order = row.GetByRole(AriaRole.Button, new() { Name = "Треба замовити", Exact = true });
        await row.ScrollIntoViewIfNeededAsync();
        var box = (await order.BoundingBoxAsync())!;
        Assert.True(box.Height >= 48 && box.Width >= 48, $"The pill is {box.Width}x{box.Height} px.");

        await order.ClickAsync();
        await Expect(Toast($"Треба замовити: {reference.Name}")).ToBeVisibleAsync();
        await Expect(row).ToHaveAttributeAsync("data-state", "toorder");
        await Expect(row.GetByRole(AriaRole.Button, new() { Name = "Куплено", Exact = true })).ToBeVisibleAsync();
        await Expect(row.GetByRole(AriaRole.Button, new() { Name = "Прибрати", Exact = true })).ToBeVisibleAsync();
        await Expect(picker.Locator(".pick-count")).ToHaveTextAsync("Обрано: 0");
        await WaitAsync(async () => (await SavedIngredientAsync(reference)) is { InStock: false, ToOrder: true }, "The ingredient was not put to order.");

        await row.GetByRole(AriaRole.Button, new() { Name = "Куплено", Exact = true }).ClickAsync();
        await Expect(row).ToHaveAttributeAsync("data-state", "instock");
        await Expect(picker.Locator(".pick-count")).ToHaveTextAsync("Обрано: 0");
        await Expect(Toast($"Куплено: {reference.Name}")).ToBeVisibleAsync();

        // «Повернути» brings back the exact previous state («Треба замовити»).
        await Toast($"Куплено: {reference.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await WaitAsync(async () => (await SavedIngredientAsync(reference)) is { InStock: false, ToOrder: true }, "«Повернути» did not restore the state.");
        await Expect(row.GetByRole(AriaRole.Button, new() { Name = "Куплено", Exact = true })).ToBeVisibleAsync();

        // Leaving «В наявності» means «Треба замовити», not the reference it came from; «Прибрати» goes to «Можна замовити».
        await row.GetByRole(AriaRole.Button, new() { Name = "Прибрати", Exact = true }).ClickAsync();
        await WaitAsync(async () => (await SavedIngredientAsync(reference)) is { InStock: false, ToOrder: false }, "«Прибрати» did not go to «Можна замовити».");
    }

    [Fact]
    public async Task When_the_pill_marks_a_selected_item_Then_it_stays_selected()
    {
        var owned = await Api.SaveAsync(Pigment(Unique("Лишається")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Вибір"), new RecipeItemDto(owned.Id, 3)) with { Weight = 0 });
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".slots .item", new() { HasText = owned.Name }).Locator(".item-main").ClickAsync();
        var picker = Dialog("Барвник");
        var row = picker.Locator(".pf-item", new() { HasText = owned.Name });

        await Expect(row).ToHaveClassAsync(new Regex(@"\bon\b"));
        await row.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true }).ClickAsync();
        await Expect(row).ToHaveAttributeAsync("data-state", "toorder");
        await Expect(row).ToHaveClassAsync(new Regex(@"\bon\b"));
        await Expect(picker.Locator(".pick-count")).ToHaveTextAsync("Обрано: 1");
        await Expect(picker.Locator(".pick-warn")).ToContainTextAsync(owned.Name);
    }

    [Fact]
    public async Task When_the_reference_is_long_Then_60_show_first_a_selected_one_beyond_stays_and_show_more_adds_the_next_page()
    {
        var prefix = Unique("Лімітна");
        var items = new List<IngredientDto>();
        for (var i = 0; i < 125; i++) items.Add(await Api.SaveAsync(Fragrance($"{prefix} {i:000}") with { InStock = false }));
        var last = items[^1];
        var recipe = await Api.SaveAsync(Recipe(Unique("Довгий"), new RecipeItemDto(last.Id, 5)) with { Weight = 0 });
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".slots .item", new() { HasText = last.Name }).Locator(".item-main").ClickAsync();
        var picker = Dialog("Запашка");
        var rows = picker.Locator(".pf-item");
        var search = picker.GetByPlaceholder("Пошук за назвою");
        await search.FillAsync(prefix);

        // 60 of «Можна замовити» plus the selected one that is beyond the page; the header counts all.
        await Expect(picker.Locator(".pf-group[data-group=orderable]")).ToContainTextAsync("Можна замовити · 125");
        await Expect(rows).ToHaveCountAsync(61);
        await Expect(rows.Filter(new() { HasText = last.Name })).ToHaveClassAsync(new Regex(@"\bon\b"));
        // Unticking the selected one beyond the page does not make it vanish under the finger.
        var lastRow = rows.Filter(new() { HasText = last.Name });
        await lastRow.GetByRole(AriaRole.Checkbox).ClickAsync();
        await Expect(lastRow).Not.ToHaveClassAsync(new Regex(@"\bon\b"));
        await Expect(lastRow).ToHaveCountAsync(1);
        await Expect(rows).ToHaveCountAsync(61);
        await picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();
        await Expect(rows).ToHaveCountAsync(121);
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(1);

        // A new query starts again from the first page; a narrow query needs no «Показати ще».
        await search.FillAsync(prefix + " ");
        await search.FillAsync(prefix);
        await Expect(rows).ToHaveCountAsync(60); // the new query forgets the unticked row's pin
        await search.FillAsync($"{prefix} 003");
        await Expect(picker.Locator(".pf-item", new() { HasText = $"{prefix} 003" })).ToHaveCountAsync(1);
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData(800, 4)]
    [InlineData(1280, 5)]
    public async Task When_on_a_tablet_Then_the_rows_are_a_grid_of_tiles_like_the_pantry(int width, int columns)
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Сітка")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник", width, width == 800 ? 1280 : 800);

        var count = await picker.Locator(".pf-list").EvaluateAsync<int>("e => getComputedStyle(e).gridTemplateColumns.split(' ').length");
        Assert.Equal(columns, count);
        var box = (await picker.BoundingBoxAsync())!;
        Assert.True(box.Width > (width == 800 ? 700 : 1100), $"The dialog is {box.Width} px wide.");
        var photo = (await picker.Locator(".pf-item .thumb").First.BoundingBoxAsync())!;
        Assert.True(Math.Abs(photo.Width / photo.Height - 4.0 / 3) < 0.02, $"The photo is {photo.Width}x{photo.Height} px.");
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(800, 1280)]
    [InlineData(1280, 800)]
    public async Task When_the_picker_opens_Then_new_ingredient_is_its_first_entry_above_the_groups(int width, int height)
    {
        await Api.SaveAsync(Pigment(Unique("Поруч")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Новий першим")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник", width, height);

        await Expect(picker.Locator(".pf-list > *").First).ToHaveClassAsync("pf-add");
        await Expect(picker.Locator(".pf-list > *").First).ToHaveTextAsync("Новий інгредієнт");
        await Page.EvaluateAsync("() => Promise.all(document.getAnimations().filter(a => a.effect?.getComputedTiming().endTime !== Infinity).map(a => a.finished))");
        var add = (await picker.Locator(".pf-add").BoundingBoxAsync())!;
        var group = (await picker.Locator(".pf-group").First.BoundingBoxAsync())!;
        Assert.True(add.Y + add.Height <= group.Y + 1, "«Новий інгредієнт» is above the first group.");
    }

    [Theory]
    [InlineData(320)]
    [InlineData(390)]
    public async Task When_on_a_phone_Then_rows_have_a_48px_photo_and_the_pencil_and_the_pill_fit_the_row(int width)
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Дуже довга назва інгредієнта для вузького екрана")) with { PhotoUrl = "/icon-192.png" });
        var recipe = await Api.SaveAsync(Recipe(Unique("Телефон")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник", width, 780);
        var row = picker.Locator(".pf-item", new() { HasText = pigment.Name });
        await row.ScrollIntoViewIfNeededAsync();

        var photo = (await row.Locator(".thumb").BoundingBoxAsync())!;
        Assert.Equal(48, photo.Width);
        Assert.Equal("flex", await picker.Locator(".pf-list").EvaluateAsync<string>("e => getComputedStyle(e).display"));
        await Expect(row.Locator("img")).ToHaveAttributeAsync("loading", "lazy");
        var box = (await row.BoundingBoxAsync())!;
        var pencil = (await row.GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).BoundingBoxAsync())!;
        var pill = (await row.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true }).BoundingBoxAsync())!;
        var name = (await row.Locator(".pf-text").BoundingBoxAsync())!;
        Assert.True(pencil.Height >= 44 && pill.Height >= 48, $"The pencil is {pencil.Height} and the pill {pill.Height} px high.");
        Assert.True(pencil.X >= box.X && pill.X + pill.Width <= box.X + box.Width + 1, "The buttons leave the row.");
        Assert.True(pencil.X + pencil.Width <= pill.X + 1, "The pencil and the pill overlap.");
        // The name has the rest of the line (truncated with an ellipsis), or, when the buttons do not fit beside it, the whole line above them.
        Assert.True(name.Width >= 95, $"The name has {name.Width}px.");
        Assert.True(name.X + name.Width <= pencil.X + 1 || name.Y + name.Height <= pencil.Y + 1, "The buttons sit on the name.");
        var page = await Page.EvaluateAsync<int[]>("() => [document.documentElement.scrollWidth, document.documentElement.clientWidth]");
        Assert.True(page[0] <= page[1], $"The page scrolls sideways at {width}px.");
    }

    [Fact]
    public async Task When_the_picker_and_the_pantry_draw_a_row_Then_it_is_the_same_markup_and_style()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Однакова")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Спільні")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        var inPicker = await ShapeAsync(picker.Locator(".pf-item", new() { HasText = pigment.Name }));
        await OpenAsync("/pantry/soap");
        await Page.GetByPlaceholder("Пошук за назвою").FillAsync(pigment.Name);
        var inPantry = await ShapeAsync(Page.Locator(".pf-item", new() { HasText = pigment.Name }));

        Assert.Equal(inPantry, inPicker);
    }

    /// <summary>The row's structure and its measured look: what must not differ between the two lists.</summary>
    private static async Task<string> ShapeAsync(ILocator row)
    {
        await Expect(row).ToBeVisibleAsync();
        return await row.EvaluateAsync<string>(@"e => {
            const s = x => { const c = getComputedStyle(x); return [x.className, c.display, c.borderRadius, c.minHeight].join(':'); };
            const pill = e.querySelector('.pf-pill');
            return [s(e), s(e.querySelector('.pf-media .thumb')), s(e.querySelector('.pf-name')), s(pill), pill.getBoundingClientRect().height].join('|')
                .replace(/ line-tone| on/g, '');
        }");
    }

    private static async Task<string> GroupOfAsync(ILocator row) => await row.EvaluateAsync<string>(
        "e => { let n = e.previousElementSibling; while (n && !n.classList.contains('pf-group')) n = n.previousElementSibling; return n?.dataset.group ?? ''; }");

    [Fact]
    public async Task When_a_pill_is_tapped_Then_the_headers_count_the_new_state_while_the_row_stays_in_its_group()
    {
        var mark = Unique("Лічильник");
        var first = await Api.SaveAsync(Pigment("А " + mark) with { InStock = false });
        await Api.SaveAsync(Pigment("Б " + mark) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Лічильник")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(mark);
        await Expect(picker.Locator(".pf-group")).ToHaveTextAsync(["Можна замовити · 2"]);

        var row = picker.Locator(".pf-item", new() { HasText = first.Name });
        await row.GetByRole(AriaRole.Button, new() { Name = "Треба замовити", Exact = true }).ClickAsync();

        await Expect(row).ToHaveAttributeAsync("data-state", "toorder");
        Assert.Equal("orderable", await GroupOfAsync(row)); // it stays where it was drawn
        await Expect(picker.Locator(".pf-group")).ToHaveTextAsync(["Можна замовити · 1"]); // the header counts the state it has now
        await Expect(picker.Locator(".pf-item")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task When_an_ingredient_is_created_in_the_picker_Then_it_is_placed_once_and_does_not_jump_groups_on_a_pill()
    {
        var soap = await Api.SaveAsync(Recipe(Unique("Нове"), []) with { Weight = 0 });
        var name = Unique("Щойно створена");
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/soap/recipes/{soap.Id}");
        await Page.Locator(".slot-empty", new() { HasText = "Барвник" }).ClickAsync();
        var picker = Dialog("Барвник");
        await picker.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Барвник");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("5");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("150");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        var row = picker.Locator(".pf-item", new() { HasText = name });
        await Expect(row).ToHaveAttributeAsync("data-state", "instock");
        Assert.Equal("instock", await GroupOfAsync(row));
        await row.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true }).ClickAsync();
        await Expect(row).ToHaveAttributeAsync("data-state", "toorder");
        Assert.Equal("instock", await GroupOfAsync(row));
    }

    [Fact]
    public async Task When_the_pill_is_pressed_with_the_keyboard_Then_it_keeps_the_focus_and_a_second_enter_does_not_close_the_picker()
    {
        var item = await Api.SaveAsync(Pigment(Unique("Клавіша пілюля")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Фокус")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        var row = picker.Locator(".pf-item", new() { HasText = item.Name });
        var pill = row.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true });

        await pill.FocusAsync();
        await Page.Keyboard.PressAsync("Enter");
        await Expect(row).ToHaveAttributeAsync("data-state", "toorder");
        await Expect(row.Locator(".pf-pill.buy")).ToBeFocusedAsync();
        await Page.Keyboard.PressAsync("Enter"); // «Куплено», not «Готово»
        await Expect(row).ToHaveAttributeAsync("data-state", "instock");
        await Expect(picker).ToBeVisibleAsync();
        await Expect(row.Locator(".pf-pill.out")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task When_escape_is_pressed_in_the_search_Then_it_clears_the_search_first_and_the_next_escape_closes_the_picker()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Ескейп")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        var search = picker.GetByPlaceholder("Пошук за назвою");

        await search.FillAsync("щось");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(search).ToHaveValueAsync("");
        await Expect(picker).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(picker).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_row_has_a_price_Then_the_checkbox_name_includes_it()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Ціна в імені")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Ім’я чекбокса")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");

        await Expect(picker.GetByRole(AriaRole.Checkbox, new() { Name = $"{pigment.Name}, " })).ToHaveCountAsync(1);
    }

    // Tag filters (issue #42): derived from colour, name and capacity, one chip row per filter.

    private static ILocator Chip(ILocator picker, string name) => picker.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    [Fact]
    public async Task When_a_category_has_no_tag_filters_Then_there_are_no_chips_and_dye_and_mold_have_their_rows()
    {
        await Api.SaveAsync(Pigment(Unique("Рожа")) with { Color = "#E39BC4" });
        await Api.SaveAsync(Pigment(Unique("Без")));
        await Api.SaveAsync(Mold(Unique("Форма пластикова"), 40));
        await Api.SaveAsync(Mold(Unique("Форма силіконова"), 120));
        var recipe = await Api.SaveAsync(Recipe(Unique("Теги")) with { Weight = 0 });

        var dye = await OpenPickerAsync(recipe, "Барвник");
        await Expect(dye.Locator(".pick-tags")).ToHaveCountAsync(1);
        await Expect(dye.GetByRole(AriaRole.Group, new() { Name = "Відтінок", Exact = true })).ToHaveCountAsync(1);
        await Expect(Chip(dye, "Рожевий")).ToHaveCountAsync(1);
        await Expect(Chip(dye, "Без кольору")).ToHaveCountAsync(1);
        await Expect(Chip(dye, "Коричневий")).ToHaveCountAsync(0); // only tags some ingredient has: no test saves a brown one
        await dye.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        var mold = await OpenPickerAsync(recipe, "Форма");
        await Expect(mold.GetByRole(AriaRole.Group, new() { Name = "Матеріал", Exact = true })).ToHaveCountAsync(1);
        await Expect(mold.GetByRole(AriaRole.Group, new() { Name = "Розмір", Exact = true })).ToHaveCountAsync(1);
        await Expect(Chip(mold, "Пластик")).ToHaveCountAsync(1);
        await Expect(Chip(mold, "Силікон")).ToHaveCountAsync(1);
        await Expect(Chip(mold, "До 50 г")).ToHaveCountAsync(1);
        // Rows have no visible label («Колір» is the picture colour): a row holds only its chips and is named for assistive technology.
        await Expect(mold.Locator(".pick-tags > :not(button)")).ToHaveCountAsync(0);
        await mold.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        var packaging = await OpenPickerAsync(recipe, "Пакування");
        await Expect(packaging.Locator(".pf-chips")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_colour_chips_are_chosen_Then_any_chip_of_the_row_matches_and_the_search_narrows_further()
    {
        var mark = Unique("Відтінки");
        var pink = await Api.SaveAsync(Pigment("А рожевий " + mark) with { Color = "#E39BC4" });
        var blue = await Api.SaveAsync(Pigment("Б синій " + mark) with { Color = "#5B78D8" });
        var custom = await Api.SaveAsync(Pigment("В свій " + mark) with { Color = "#123456" });
        var none = await Api.SaveAsync(Pigment("Г безбарвний " + mark));
        var recipe = await Api.SaveAsync(Recipe(Unique("Відтінки")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(mark);
        var rows = picker.Locator(".pf-item .pf-name");

        await Expect(rows).ToHaveTextAsync([pink.Name, blue.Name, custom.Name, none.Name]);
        await Chip(picker, "Рожевий").ClickAsync();
        await Expect(Chip(picker, "Рожевий")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Chip(picker, "Рожевий").Locator(".ph-check")).ToHaveCountAsync(1); // a chosen chip shows the check, as in «Комора»
        await Expect(Chip(picker, "Синій").Locator(".pf-dot")).ToHaveCountAsync(1);
        await Expect(rows).ToHaveTextAsync([pink.Name]);
        await Chip(picker, "Синій").ClickAsync();
        await Expect(rows).ToHaveTextAsync([pink.Name, blue.Name]);
        await Chip(picker, "Свій колір").ClickAsync();
        await Expect(rows).ToHaveTextAsync([pink.Name, blue.Name, custom.Name]);
        await Chip(picker, "Без кольору").ClickAsync();
        await Expect(rows).ToHaveCountAsync(4);

        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(blue.Name);
        await Expect(rows).ToHaveTextAsync([blue.Name]);
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(mark);
        await Chip(picker, "Без кольору").ClickAsync();
        await Chip(picker, "Свій колір").ClickAsync();
        await Chip(picker, "Синій").ClickAsync();
        await Chip(picker, "Рожевий").ClickAsync();
        await Expect(rows).ToHaveCountAsync(4); // no chip chosen: no filter
    }

    [Fact]
    public async Task When_two_rows_are_chosen_Then_they_combine_with_and_and_the_edges_of_the_bands_hold()
    {
        var mark = Unique("Форми");
        var plasticSmall = await Api.SaveAsync(Mold("А пластикова мала " + mark, 49));
        var plasticEdge = await Api.SaveAsync(Mold("Б пластикова межа " + mark, 50));
        var siliconeSmall = await Api.SaveAsync(Mold("В силіконова мала " + mark, 40));
        var siliconeBig = await Api.SaveAsync(Mold("Г силіконова велика " + mark, 150));
        var other = await Api.SaveAsync(Mold("Д дивна " + mark, 120));
        var recipe = await Api.SaveAsync(Recipe(Unique("Форми")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Форма");
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(mark);
        var rows = picker.Locator(".pf-item .pf-name");

        await Chip(picker, "Пластик").ClickAsync();
        await Expect(rows).ToHaveTextAsync([plasticSmall.Name, plasticEdge.Name]);
        await Chip(picker, "До 50 г").ClickAsync();
        await Expect(rows).ToHaveTextAsync([plasticSmall.Name]);
        await Chip(picker, "50–100 г").ClickAsync(); // a second chip of the size row: any of them
        await Expect(rows).ToHaveTextAsync([plasticSmall.Name, plasticEdge.Name]);
        await Chip(picker, "Силікон").ClickAsync(); // a second chip of the material row
        await Expect(rows).ToHaveTextAsync([plasticSmall.Name, plasticEdge.Name, siliconeSmall.Name]);
        await Chip(picker, "Пластик").ClickAsync();
        await Chip(picker, "Силікон").ClickAsync();
        await Chip(picker, "50–100 г").ClickAsync();
        await Chip(picker, "До 50 г").ClickAsync();
        await Chip(picker, "Інший").ClickAsync();
        await Expect(rows).ToHaveTextAsync([other.Name]);
        await Chip(picker, "Від 150 г").ClickAsync();
        await Expect(picker.Locator(".empty-note")).ToHaveTextAsync("Нічого не знайдено."); // the chips, not the search, left nothing
        await Chip(picker, "Інший").ClickAsync();
        await Expect(rows).ToHaveTextAsync([siliconeBig.Name]);
    }

    [Fact]
    public async Task When_a_chip_changes_Then_the_paging_starts_again_and_a_picked_item_stays_visible()
    {
        var prefix = Unique("Сторінки");
        var pigments = new List<IngredientDto>();
        for (var i = 0; i < 70; i++)
            pigments.Add(await Api.SaveAsync(Pigment($"{prefix} {i:000}") with { InStock = false, Color = i < 65 ? "#E39BC4" : "#5B78D8" }));
        var picked = pigments[^1]; // blue
        var recipe = await Api.SaveAsync(Recipe(Unique("Сторінки"), new RecipeItemDto(picked.Id, 3)) with { Weight = 0 });
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".slots .item", new() { HasText = picked.Name }).Locator(".item-main").ClickAsync();
        var picker = Dialog("Барвник");
        var rows = picker.Locator(".pf-item");
        await picker.GetByPlaceholder("Пошук за назвою").FillAsync(prefix);

        await Chip(picker, "Рожевий").ClickAsync();
        await Expect(rows).ToHaveCountAsync(61); // a page of 60 and the picked blue one, which the chip does not hide
        await Expect(rows.Filter(new() { HasText = picked.Name })).ToHaveClassAsync(new Regex(@"\bon\b"));
        await picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();
        await Expect(rows).ToHaveCountAsync(66);
        await Chip(picker, "Синій").ClickAsync();
        await Expect(rows).ToHaveCountAsync(61); // 70 match now, but the page started again: 60 and the picked one beyond it
        await Expect(picker.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task When_a_chip_changes_Then_a_marked_row_keeps_its_group_and_a_search_with_no_match_still_blames_the_search()
    {
        var mark = Unique("Група");
        var pink = await Api.SaveAsync(Pigment("А рожевий " + mark) with { Color = "#E39BC4" });
        await Api.SaveAsync(Pigment("Б синій " + mark) with { Color = "#5B78D8" });
        var recipe = await Api.SaveAsync(Recipe(Unique("Група")) with { Weight = 0 });
        var picker = await OpenPickerAsync(recipe, "Барвник");
        var search = picker.GetByPlaceholder("Пошук за назвою");
        await search.FillAsync(mark);
        var row = picker.Locator(".pf-item", new() { HasText = pink.Name });

        await Chip(picker, "Рожевий").ClickAsync();
        await row.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true }).ClickAsync();
        await Expect(row.GetByRole(AriaRole.Button, new() { Name = "Куплено", Exact = true })).ToHaveCountAsync(1);
        await Chip(picker, "Синій").ClickAsync();
        await Expect(picker.Locator(".pf-item")).ToHaveCountAsync(2);
        await Expect(picker.Locator(".pf-group")).ToHaveTextAsync(["В наявності · 1"]); // the marked row was not moved to another group by the chip

        await search.FillAsync("ящкпдлжєфв");
        await Expect(picker.Locator(".empty-note")).ToHaveTextAsync("Нічого не знайдено за «ящкпдлжєфв».");
    }

    [Fact]
    public async Task When_the_category_is_wax_or_a_perfume_base_Then_there_are_no_colour_chips_only_dyes_have_them()
    {
        await Api.SaveAsync(Wax(Unique("Віск рожевий")) with { Color = "#E39BC4" });
        await Api.SaveAsync(Wax(Unique("Віск синій")) with { Color = "#5B78D8" });
        await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.PerfumeBase, Unique("Основа рожева"), MeasureUnit.Milliliter, 1, Packs(100, 200), null, 1, null) with { Color = "#E39BC4" });
        await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.PerfumeBase, Unique("Основа синя"), MeasureUnit.Milliliter, 1, Packs(100, 200), null, 1, null) with { Color = "#5B78D8" });
        var candle = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка без чипів")) with { Weight = 0 });
        var perfume = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Парфум без чипів")) with { Weight = 0 });

        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/candle/recipes/{candle.Id}");
        await Page.Locator(".slot-empty", new() { HasText = "Віск" }).ClickAsync();
        var wax = Dialog("Віск");
        await Expect(wax.Locator(".pf-item").First).ToBeVisibleAsync();
        await Expect(wax.Locator(".pf-chips")).ToHaveCountAsync(0);

        await OpenAsync($"/perfume/recipes/{perfume.Id}");
        await Page.Locator(".slot-empty", new() { HasText = "Основа" }).ClickAsync();
        var perfumeBase = Dialog("Основа");
        await Expect(perfumeBase.Locator(".pf-item").First).ToBeVisibleAsync();
        await Expect(perfumeBase.Locator(".pf-chips")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_the_amount_is_typed_by_hand_Then_the_row_meta_has_no_portion_and_another_candle_category_keeps_it()
    {
        var scent = await Api.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Запашка"), MeasureUnit.Gram, 14));
        var label = await Api.SaveAsync(CandleItem(CategoryKey.Packaging, Unique("Етикетка"), MeasureUnit.Piece, 2));
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка"), new RecipeItemDto(scent.Id, 5), new RecipeItemDto(label.Id, 2)) with { Weight = 0 });
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/candle/recipes/{recipe.Id}");

        await Page.Locator(".slots .item", new() { HasText = scent.Name }).Locator(".item-main").ClickAsync();
        var scents = Dialog("Запашка");
        await scents.GetByPlaceholder("Пошук").FillAsync(scent.Name);
        var meta = scents.Locator(".pf-item", new() { HasText = scent.Name }).Locator(".pf-meta");
        await Expect(meta).ToContainTextAsync("/ г");
        await Expect(meta).Not.ToContainTextAsync("порція");
        await Page.Keyboard.PressAsync("Escape"); // the first Escape clears the search
        await Page.Keyboard.PressAsync("Escape");
        await Expect(scents).ToHaveCountAsync(0);

        await Page.Locator(".slots .item", new() { HasText = label.Name }).Locator(".item-main").ClickAsync();
        var packs = Dialog("Пакування");
        await packs.GetByPlaceholder("Пошук").FillAsync(label.Name);
        await Expect(packs.Locator(".pf-item", new() { HasText = label.Name }).Locator(".pf-meta")).ToContainTextAsync("порція 2 шт");
    }
}
