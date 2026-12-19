using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>Escape closes the top layer one press at a time, Enter presses a sheet's main button, a swipe down closes a sheet.</summary>
public class KeyboardTests(AppFixture app) : UiTest(app)
{
    private ILocator Item(string name) => Page.Locator(".slots .item", new() { HasText = name });

    private ILocator Picker(string category) => Page.GetByRole(AriaRole.Dialog, new() { Name = category, Exact = true });

    private async Task<(IngredientDto Pigment, RecipeDto Recipe)> RecipeWithPigmentAsync(string name, string? photo = null)
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Охра")) with { PhotoUrl = photo });
        var recipe = await Api.SaveAsync(Recipe(Unique(name), new RecipeItemDto(pigment.Id, 3)));
        return (pigment, recipe);
    }

    private async Task<ILocator> OpenFormAsync(IngredientDto pigment, RecipeDto recipe)
    {
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        var search = Picker("Барвник").GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(pigment.Name);
        await Picker("Барвник").Locator(".pf-item", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        return Dialog($"{pigment.Name} · Барвник");
    }

    private Task SettleAsync() => Page.EvaluateAsync(
        "() => Promise.all(document.getAnimations().filter(a => a.effect?.getComputedTiming().endTime !== Infinity).map(a => a.finished))");

    [Fact]
    public async Task When_Escape_is_pressed_over_the_photo_the_form_and_the_picker_Then_each_press_closes_only_the_top_one_and_the_last_leaves_the_recipe()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Шари", "/icon-192.png");
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Збільшити фото" }).ClickAsync(new() { Position = new() { X = 10, Y = 46 } });
        await Expect(Page.Locator(".viewer")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator(".viewer")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));

        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        await Picker("Барвник").GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Барвник");
        await Expect(form).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");
        await Expect(form).ToHaveCountAsync(0);
        await Expect(Picker("Барвник")).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Picker("Барвник")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        Assert.Equal(HttpStatusCode.OK, (await Api.GetAsync($"/api/recipes/{recipe.Id}")).StatusCode);
    }

    [Fact]
    public async Task When_Escape_is_pressed_in_the_amount_panel_Then_the_typed_amount_is_kept_and_only_the_panel_closes()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Крапля");
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Item(pigment.Name).GetByLabel($"Кількість: {pigment.Name}").ClickAsync();
        var panel = Dialog($"Кількість: {pigment.Name}");

        await panel.GetByLabel("Кількість", new() { Exact = true }).FillAsync("7");
        await panel.GetByLabel("Кількість", new() { Exact = true }).PressAsync("Escape");

        await Expect(panel).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Expect(Item(pigment.Name).GetByLabel($"Кількість: {pigment.Name}")).ToContainTextAsync("7");
        await SavedRecipeAsync(recipe.Id, r => r.Items.Single().Amount == 7);
    }

    [Fact]
    public async Task When_Escape_is_pressed_in_the_recipe_menu_Then_the_menu_closes_and_the_recipe_stays()
    {
        var (_, recipe) = await RecipeWithPigmentAsync("Меню");
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" }).ClickAsync();
        await Expect(Dialog("Дії з рецептом")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");

        await Expect(Dialog("Дії з рецептом")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
    }

    [Fact]
    public async Task When_Escape_is_pressed_in_the_settings_Then_the_sheet_closes_and_the_list_stays()
    {
        await OpenAsync("/soap");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Налаштування" }).ClickAsync();
        await Expect(Dialog("Налаштування")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Dialog("Налаштування")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
    }

    [Fact]
    public async Task When_Escape_is_pressed_twice_on_an_untouched_new_recipe_Then_the_first_ends_the_name_edit_and_the_second_leaves_and_discards_it()
    {
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.GetByLabel("Назва рецепта")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{id}"));

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await WaitAsync(async () => (await Api.GetAsync($"/api/recipes/{id}")).StatusCode == HttpStatusCode.NotFound,
            "The untouched recipe was not discarded.");
    }

    [Fact]
    public async Task When_a_recipe_is_created_before_the_slow_list_arrives_Then_the_new_recipe_opens_and_stays_in_the_list()
    {
        // The list is read before the recipe exists but arrives after it was saved (a slow network, a busy machine).
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Page.RouteAsync(new Regex(@"/api/recipes\?line=Soap$"), async route =>
        {
            var stale = await route.FetchAsync();
            await saved.Task.WaitAsync(TimeSpan.FromSeconds(20));
            await route.FulfillAsync(new() { Response = stale });
        });
        // The client saved the recipe and moved to its screen; only now does the list that was read before it arrive.
        Page.FrameNavigated += (_, frame) =>
        {
            if (frame.Url.Contains("/recipes/")) saved.TrySetResult();
        };
        await Page.GotoAsync("/soap");
        await Expect(Page.Locator(".screen")).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();

        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        await Expect(Page.GetByText("Рецепт не знайдено")).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Escape");
    }

    [Fact]
    public async Task When_Escape_is_pressed_while_brewing_Then_the_screen_is_left_and_the_count_and_ticks_are_kept()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Тиша");
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".costbar").GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}/brew$"));
        var count = Page.GetByLabel("Кількість штук");
        var check = Page.GetByRole(AriaRole.Checkbox, new() { Name = pigment.Name });
        await count.FillAsync("4");
        await count.PressAsync("Tab");
        await check.ClickAsync();
        await Expect(check).ToHaveAttributeAsync("aria-checked", "true");

        await Page.Keyboard.PressAsync("Escape");

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Page.Locator(".costbar").GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Expect(count).ToHaveValueAsync("4");
        await Expect(check).ToHaveAttributeAsync("aria-checked", "true");
        Assert.Null((await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{recipe.Id}"))!.LastBatch);
    }

    [Fact]
    public async Task When_Enter_is_pressed_in_the_ingredient_name_Then_the_form_is_saved_and_closed()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Ентер");
        var form = await OpenFormAsync(pigment, recipe);
        var name = Unique("Перейменована");

        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Назва").PressAsync("Enter");

        await Expect(form).ToHaveCountAsync(0);
        await WaitAsync(async () => (await SavedIngredientAsync(pigment)).Name == name, "Enter did not save the ingredient.");
    }

    [Fact]
    public async Task When_a_changed_ingredient_is_closed_Then_it_asks_to_save_and_not_saving_drops_the_change()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Зміни");
        var form = await OpenFormAsync(pigment, recipe);
        var confirm = Dialog("Зберегти зміни?");

        await form.GetByLabel("Назва").FillAsync(pigment.Name + " змінено");
        await Page.Keyboard.PressAsync("Escape");

        await Expect(confirm).ToBeVisibleAsync();
        await Expect(confirm).ToContainTextAsync("Ви змінили інгредієнт. Якщо не зберегти, зміни зникнуть.");
        await Expect(form).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");
        await Expect(confirm).ToHaveCountAsync(0);
        await Expect(form.GetByLabel("Назва")).ToHaveValueAsync(pigment.Name + " змінено");

        await Page.Keyboard.PressAsync("Escape");
        await confirm.GetByRole(AriaRole.Button, new() { Name = "Не зберігати" }).ClickAsync();

        await Expect(confirm).ToHaveCountAsync(0);
        await Expect(form).ToHaveCountAsync(0);
        await Expect(Picker("Барвник")).ToBeVisibleAsync();
        Assert.Equal(pigment.Name, (await SavedIngredientAsync(pigment)).Name);
    }

    [Fact]
    public async Task When_a_changed_ingredient_is_closed_and_the_change_is_saved_Then_the_form_closes_with_it_saved()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Зберегти");
        var form = await OpenFormAsync(pigment, recipe);
        var name = Unique("Збережена");

        await form.GetByLabel("Назва").FillAsync(name);
        await Page.Keyboard.PressAsync("Escape");
        await Dialog("Зберегти зміни?").GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await WaitAsync(async () => (await SavedIngredientAsync(pigment)).Name == name, "The change was not saved.");
    }

    [Fact]
    public async Task When_an_unchanged_ingredient_is_closed_Then_it_closes_without_a_question()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Без змін");
        var form = await OpenFormAsync(pigment, recipe);
        await Expect(form).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Dialog("Зберегти зміни?")).ToHaveCountAsync(0);
        await Expect(Picker("Барвник")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_scrim_of_a_changed_ingredient_form_is_tapped_Then_it_asks_to_save_and_keeps_the_form()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Тло");
        var form = await OpenFormAsync(pigment, recipe);
        await form.GetByLabel("Назва").FillAsync(pigment.Name + " змінено");
        await SettleAsync();

        await Page.Locator(".scrim.top").ClickAsync(new() { Position = new() { X = 20, Y = 20 } });

        await Expect(Dialog("Зберегти зміни?")).ToBeVisibleAsync();
        await Expect(form).ToBeVisibleAsync();
        await Expect(form.GetByLabel("Назва")).ToHaveValueAsync(pigment.Name + " змінено");
        Assert.Equal(pigment.Name, (await SavedIngredientAsync(pigment)).Name);
    }

    [Fact]
    public async Task When_Escape_is_pressed_in_the_photo_chooser_Then_only_the_chooser_closes()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Вибір фото")));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Змінити фото" }).ClickAsync();
        await Expect(Dialog("Змінити фото")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");

        await Expect(Dialog("Змінити фото")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
    }

    [Fact]
    public async Task When_Enter_is_pressed_in_the_picker_search_Then_the_picker_stays_open_and_nothing_is_picked()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Пошук");
        var word = Unique("Шукана");
        for (var i = 0; i < 7; i++) await Api.SaveAsync(Pigment($"{word} {i}"));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        var picker = Picker("Барвник");
        var search = picker.GetByPlaceholder("Пошук");
        await search.FillAsync(word);
        await Expect(picker.Locator(".pf-item", new() { HasText = word })).ToHaveCountAsync(7);

        await search.PressAsync("Enter");

        await Expect(search).Not.ToBeFocusedAsync();
        await Page.WaitForTimeoutAsync(300);
        await Expect(picker).ToBeVisibleAsync();
        await Expect(picker.Locator(".pf-item.on", new() { HasText = word })).ToHaveCountAsync(0);
        Assert.Single((await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{recipe.Id}"))!.Items);
    }

    [Fact]
    public async Task When_the_picker_is_open_Then_only_its_grabber_and_title_are_drag_handles_and_the_search_keeps_its_cursor()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Курсор");
        var word = Unique("Курсорна");
        for (var i = 0; i < 7; i++) await Api.SaveAsync(Pigment($"{word} {i}"));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        var picker = Picker("Барвник");
        await Expect(picker).ToBeVisibleAsync();

        static string Style(string property) => $"e => getComputedStyle(e).getPropertyValue('{property}')";
        Assert.Equal("grab", await picker.Locator(".grabber").EvaluateAsync<string>(Style("cursor")));
        Assert.Equal("none", await picker.Locator(".grabber").EvaluateAsync<string>(Style("touch-action")));
        Assert.NotEqual("grab", await picker.GetByPlaceholder("Пошук").EvaluateAsync<string>(Style("cursor")));
        Assert.NotEqual("none", await picker.Locator(".sheet-head").EvaluateAsync<string>(Style("touch-action")));
        Assert.NotEqual("none", await picker.GetByPlaceholder("Пошук").EvaluateAsync<string>(Style("touch-action")));
    }

    [Fact]
    public async Task When_the_grabber_is_swiped_down_Then_the_sheet_closes_and_a_short_drag_leaves_it_open()
    {
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Налаштування" }).ClickAsync();
        var sheet = Dialog("Налаштування");
        await Expect(sheet).ToBeVisibleAsync();
        await SettleAsync();
        var grab = (await sheet.Locator(".grabber").BoundingBoxAsync())!;
        var x = grab.X + grab.Width / 2;
        var y = grab.Y + grab.Height / 2;

        await Page.Mouse.MoveAsync(x, y);
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(x, y + 30, new() { Steps = 5 });
        await Page.Mouse.UpAsync();
        await Page.WaitForTimeoutAsync(400);
        await Expect(sheet).ToBeVisibleAsync();
        Assert.Equal("", await sheet.EvaluateAsync<string>("e => e.style.transform + e.style.transition + e.style.animation"));

        await Page.Mouse.MoveAsync(x, y);
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(x, y + 240, new() { Steps = 12 });
        await Page.Mouse.UpAsync();

        await Expect(sheet).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
    }
}
