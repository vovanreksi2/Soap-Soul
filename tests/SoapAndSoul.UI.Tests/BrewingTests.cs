using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

public class BrewingTests(AppFixture app) : UiTest(app)
{
    private ILocator Row(string name) => Page.Locator(".swipe", new() { HasText = name });

    private ILocator Count => Page.GetByLabel("Кількість штук");

    private ILocator Check(string name) => Page.GetByRole(AriaRole.Checkbox, new() { Name = name });

    private ILocator Finish => Page.Locator(".brew-done");

    /// <summary>«Готово» and «Повернути» on the finished screen (by class: the toast has its own «Повернути»).</summary>
    private ILocator Close => Page.Locator(".brew-close");

    private ILocator Undo => Page.Locator(".brew-undo");

    private ILocator Art => Page.Locator(".brew-art");

    private ILocator Caption => Page.Locator(".brew-art .cap");

    private Task<RecipeDto?> GetAsync(Guid id) => Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{id}");

    private async Task<(IngredientDto Pigment, RecipeDto Recipe)> RecipeWithPigmentAsync(string name)
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Охра")));
        var recipe = await Api.SaveAsync(Recipe(Unique(name), new RecipeItemDto(pigment.Id, 3)));
        return (pigment, recipe);
    }

    [Fact]
    public async Task When_ingredients_have_colours_Then_the_picture_uses_them_once_they_are_ticked()
    {
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Кремова основа")) with { Color = "#F3EAD9" });
        var violet = await Api.SaveAsync(Pigment(Unique("Фіолет")) with { Color = "#8E6AD8" });
        var plain = await Api.SaveAsync(Pigment(Unique("Без кольору")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Кольорове"), new RecipeItemDto(soapBase.Id, 100), new RecipeItemDto(violet.Id, 3), new RecipeItemDto(plain.Id, 3)));
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        // Nothing ticked: nothing is drawn, so no colour is set.
        await Expect(Art).Not.ToHaveAttributeAsync("style", new Regex("--art-"));

        await Check(soapBase.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("style", "--art-fill:#F3EAD9;");
        await Expect(Art.Locator(".f-fill")).ToHaveCSSAsync("fill", "rgb(243, 234, 217)");

        await Check(violet.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("style", "--art-fill:#F3EAD9;--art-tint-1:#8E6AD8;--art-tint:#8E6AD8;");
        await Expect(Art.Locator(".sw1")).ToHaveCSSAsync("fill", "rgb(142, 106, 216)");

        // An ingredient without a colour leaves the default token in place for its mark.
        await Check(plain.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("style", "--art-fill:#F3EAD9;--art-tint-1:#8E6AD8;--art-tint:#8E6AD8;");
        await Expect(Art).ToHaveAttributeAsync("data-on", new Regex("tint2"));
    }

    [Fact]
    public async Task When_the_first_dye_has_no_colour_Then_the_jar_takes_the_first_dye_that_has_one()
    {
        var jar = await Api.SaveAsync(Container(Unique("Склянка"), grams: 170));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var plain = await Api.SaveAsync(CandleItem(CategoryKey.Dye, Unique("Без кольору"), MeasureUnit.Gram, 0.5m));
        var rose = await Api.SaveAsync(CandleItem(CategoryKey.Dye, Unique("Рожевий"), MeasureUnit.Gram, 0.5m) with { Color = "#E39BC4" });
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Два барвники"),
            new RecipeItemDto(jar.Id, 1), new RecipeItemDto(wax.Id, 170), new RecipeItemDto(plain.Id, 0.5m), new RecipeItemDto(rose.Id, 0.5m)));
        await OpenAsync($"/candle/recipes/{recipe.Id}/brew");

        await Check(jar.Name).ClickAsync();
        await Check(wax.Name).ClickAsync();
        await Check(plain.Name).ClickAsync();
        await Check(rose.Name).ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("style", "--art-tint-2:#E39BC4;--art-tint:#E39BC4;");
        await Expect(Art.Locator(".art-wax-tint")).ToHaveCSSAsync("fill", "rgb(227, 155, 196)");
    }

    [Fact]
    public async Task When_brewing_from_the_card_Then_the_batch_is_recorded_and_undo_brings_back_the_draft_and_the_session()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Варимо");
        await OpenAsync("/soap");
        await Expect(Row(recipe.Name).Locator(".tag-draft")).ToBeVisibleAsync();

        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = $"Зварити: {recipe.Name}" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}/brew$"));
        await Expect(Page.Locator(".brew-title")).ToHaveTextAsync("Варіння" + recipe.Name);
        await Expect(Count).ToHaveValueAsync("1");
        var more = Count.Locator("..").GetByRole(AriaRole.Button, new() { Name = "Більше" });
        await more.ClickAsync();
        await more.ClickAsync();
        await Expect(Check(pigment.Name).Locator(".amt")).ToHaveTextAsync("9 крап3 крап × 3");
        await Expect(Page.Locator(".brew-count .totals")).ToContainTextAsync("Разом 300 г");
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Додано 0 з 1");

        await Check(pigment.Name).ClickAsync();
        await Expect(Check(pigment.Name)).ToHaveAttributeAsync("aria-checked", "true");
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Усе додано");
        await Finish.ClickAsync();
        await Expect(Close).ToBeVisibleAsync();
        await Close.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        var toast = Toast("Партію записано: 3 шт");
        await Expect(toast).ToBeVisibleAsync();
        await Expect(Row(recipe.Name).Locator(".row-desc")).ToHaveTextAsync("Варили сьогодні · 3 шт");
        await Expect(Row(recipe.Name).Locator(".tag-draft")).ToHaveCountAsync(0);
        var saved = await GetAsync(recipe.Id);
        Assert.Equal(3, saved!.LastBatch?.Pieces);
        Assert.False(saved.IsDraft);

        await toast.GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Row(recipe.Name).Locator(".tag-draft")).ToBeVisibleAsync();
        Assert.Null((await GetAsync(recipe.Id))!.LastBatch);
        // Undo was for an accidental tap: the count and the ticks are still there.
        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Expect(Count).ToHaveValueAsync("3");
        await Expect(Check(pigment.Name)).ToHaveAttributeAsync("aria-checked", "true");
    }

    [Fact]
    public async Task When_brewing_from_the_cost_bar_Then_the_last_edit_is_saved_first_and_leaving_keeps_the_count_and_ticks()
    {
        var (pigment, recipe) = await RecipeWithPigmentAsync("Не поспішай");
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Page.Locator(".slots .item", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        await Page.Locator(".costbar").GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}/brew$"));
        await Expect(Check(pigment.Name).Locator(".amt b")).ToHaveTextAsync("4 крап");
        await Count.FillAsync("5");
        await Count.PressAsync("Tab");
        await Expect(Check(pigment.Name).Locator(".amt b")).ToHaveTextAsync("20 крап");
        await Check(pigment.Name).ClickAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Page.Locator(".costbar").GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Expect(Count).ToHaveValueAsync("5");
        await Expect(Check(pigment.Name)).ToHaveAttributeAsync("aria-checked", "true");
        // Leaving records nothing, and the count is not saved until a batch is.
        var saved = await GetAsync(recipe.Id);
        Assert.Null(saved!.LastBatch);
        Assert.Equal(1, saved.BatchSize);
    }

    [Fact]
    public async Task When_an_ingredient_runs_out_Then_it_is_marked_for_buying_and_the_mold_is_not_on_the_checklist()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Квадрат"), capacity: 100));
        var pigment = await Api.SaveAsync(Pigment(Unique("Індиго")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Квадратне"), new RecipeItemDto(mold.Id, 1), new RecipeItemDto(pigment.Id, 3)));
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        await Expect(Page.Locator(".reusable")).ToHaveTextAsync($"Форма: {mold.Name} · по 100 г на штуку");
        await Expect(Page.GetByRole(AriaRole.Checkbox)).ToHaveCountAsync(1);
        var ranOut = Page.GetByRole(AriaRole.Button, new() { Name = $"Закінчилось: {pigment.Name}" });
        await Expect(ranOut).ToHaveAttributeAsync("aria-pressed", "false");

        await ranOut.ClickAsync();

        await Expect(ranOut).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Check(pigment.Name)).ToContainTextAsync("Немає в наявності");
        await WaitForStockAsync(pigment.Id, inStock: false);

        await ranOut.ClickAsync();

        await Expect(ranOut).ToHaveAttributeAsync("aria-pressed", "false");
        await WaitForStockAsync(pigment.Id, inStock: true);

        // Opened by its address, so «Вийти» goes to the recipe.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
    }

    [Fact]
    public async Task When_the_response_is_lost_Then_the_screen_stays_and_the_retry_records_the_batch_once()
    {
        var (_, recipe) = await RecipeWithPigmentAsync("Слабкий вайфай");
        // The server records the batch, but the answer never arrives.
        await Page.RouteAsync("**/api/recipes/*/batches/*", async route =>
        {
            await route.FetchAsync();
            await route.AbortAsync();
        });
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        await Finish.ClickAsync();

        await Expect(Toast("Не вдалося записати партію")).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/brew$"));
        await Expect(Finish).ToBeEnabledAsync();
        Assert.NotNull((await GetAsync(recipe.Id))!.LastBatch);

        await Page.UnrouteAllAsync();
        await Finish.ClickAsync();
        await Close.ClickAsync();

        var toast = Toast("Партію записано: 1 шт");
        await Expect(toast).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await toast.GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        // Had the retry recorded a second batch, undoing one would leave the other.
        await WaitAsync(async () => (await GetAsync(recipe.Id))!.LastBatch is null, "The batch was recorded twice.");
        await Expect(Page.Locator(".recipe-status .tag-draft")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_batch_is_recorded_after_leaving_Then_the_current_page_stays_and_undo_is_still_offered()
    {
        var (_, recipe) = await RecipeWithPigmentAsync("Повільно");
        await Page.RouteAsync("**/api/recipes/*/batches/*", async route =>
        {
            await Task.Delay(1500);
            await route.ContinueAsync();
        });
        await OpenAsync("/soap");
        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();

        await Finish.ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Row(recipe.Name).Locator(".card-main").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));

        await Expect(Toast("Партію записано: 1 шт")).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(500);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Expect(Page.Locator(".recipe-status .last-batch")).ToContainTextAsync("Варили сьогодні · 1 шт");
    }

    [Fact]
    public async Task When_a_count_above_999_is_typed_Then_it_shows_the_999_that_will_be_recorded()
    {
        var (_, recipe) = await RecipeWithPigmentAsync("Велика партія");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        await Count.FillAsync("999");
        await Count.PressAsync("Tab");
        await Expect(Count).ToHaveValueAsync("999");
        await Count.FillAsync("1500");
        await Count.PressAsync("Tab");

        await Expect(Count).ToHaveValueAsync("999");
    }

    [Fact]
    public async Task When_a_recipe_is_empty_Then_it_cannot_be_brewed_and_perfume_is_mixed()
    {
        var empty = await Api.SaveAsync(Recipe(Unique("Порожній")));
        var mold = await Api.SaveAsync(Mold(Unique("Лише форма")));
        var moldOnly = await Api.SaveAsync(Recipe(Unique("Тільки форма"), new RecipeItemDto(mold.Id, 1)));
        var bottle = await Api.SaveAsync(Bottle(Unique("Ролер"), volume: 10));
        var perfume = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Аромат"), new RecipeItemDto(bottle.Id, 1)));

        await OpenAsync("/soap");
        await Expect(Row(empty.Name)).ToBeVisibleAsync();
        await Expect(Row(empty.Name).Locator(".card-brew")).ToHaveCountAsync(0);
        await Expect(Row(moldOnly.Name).Locator(".card-brew")).ToHaveCountAsync(0); // nothing to add: the mold is reused
        await OpenAsync($"/soap/recipes/{empty.Id}");
        await Expect(Page.Locator(".costbar").GetByRole(AriaRole.Button, new() { Name = "Зварити" })).ToBeDisabledAsync();

        await OpenAsync("/perfume");
        await Row(perfume.Name).GetByRole(AriaRole.Button, new() { Name = $"Змішати: {perfume.Name}" }).ClickAsync();

        await Expect(Page.Locator(".brew-title small")).ToHaveTextAsync("Змішування");
        await Expect(Finish).ToHaveTextAsync("Партію змішано");
        await Expect(Check(bottle.Name)).ToBeVisibleAsync();
    }

    private async Task<(IngredientDto Mold, IngredientDto Base, IngredientDto Pigment, IngredientDto Fragrance, RecipeDto Recipe)> FullSoapAsync(string name)
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 100));
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var pigment = await Api.SaveAsync(Pigment(Unique("Охра")));
        var fragrance = await Api.SaveAsync(Fragrance(name: Unique("Лаванда")));
        var recipe = await Api.SaveAsync(Recipe(Unique(name), new RecipeItemDto(mold.Id, 1), new RecipeItemDto(soapBase.Id, 100),
            new RecipeItemDto(pigment.Id, 3), new RecipeItemDto(fragrance.Id, 10)));
        return (mold, soapBase, pigment, fragrance, recipe);
    }

    [Fact]
    public async Task When_ingredients_are_ticked_Then_the_layers_and_the_caption_follow_in_any_order()
    {
        var (_, soapBase, pigment, fragrance, recipe) = await FullSoapAsync("Картинка");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        await Expect(Art).ToHaveAttributeAsync("data-shape", "mold");
        await Expect(Art).ToHaveAttributeAsync("data-finished", "false");
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel"); // the reused mold is there from the start
        await Expect(Caption).ToContainTextAsync("Ще нічого не додано");

        await Check(pigment.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel tint");
        await Expect(Caption).ToContainTextAsync("Додано колір");

        await Check(fragrance.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel tint scent");
        await Expect(Caption).ToContainTextAsync("Додано аромат");

        await Check(soapBase.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel fill tint scent");
        await Expect(Caption).ToContainTextAsync("Основу залито");
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Усе додано");
        await Expect(Caption).ToContainTextAsync("Залишилось натиснути «Партію зварено»");

        await Check(soapBase.Name).ClickAsync(); // un-ticked: the caption falls back to the count
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel tint scent");
        await Expect(Caption).ToContainTextAsync("Додано 2 з 3");
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Додано 2 з 3");
        await Expect(Page.Locator(".brew-foot .bar")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_the_batch_is_recorded_Then_the_screen_stays_with_the_finished_piece_and_the_ticks_are_locked()
    {
        var (_, _, pigment, _, recipe) = await FullSoapAsync("Готове мило");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(pigment.Name).ClickAsync();

        await Finish.ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        // Every layer of the recipe, not only what was ticked.
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel fill tint scent");
        await Expect(Caption).ToContainTextAsync("Мило готове");
        await Expect(Caption).ToContainTextAsync("Партію записано: 1 шт");
        await Expect(Page).ToHaveURLAsync(new Regex("/brew$"));
        await Expect(Check(pigment.Name)).ToBeDisabledAsync();
        await Expect(Count).ToBeDisabledAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Більше" })).ToBeDisabledAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = $"Закінчилось: {pigment.Name}" })).ToBeEnabledAsync();
        await Expect(Finish).ToHaveCountAsync(0);
        Assert.NotNull((await GetAsync(recipe.Id))!.LastBatch);
        await Expect(Toast("Партію записано")).ToHaveCountAsync(0); // the toast comes when the screen is left
    }

    [Fact]
    public async Task When_the_finished_screen_is_undone_Then_the_batch_is_gone_and_the_ticks_are_back_and_it_can_finish_again()
    {
        var (_, _, pigment, _, recipe) = await FullSoapAsync("Передумала");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(pigment.Name).ClickAsync();
        await Finish.ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");

        await Undo.ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "false");
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel tint");
        await Expect(Check(pigment.Name)).ToHaveAttributeAsync("aria-checked", "true");
        await Expect(Check(pigment.Name)).ToBeEnabledAsync();
        await Expect(Count).ToBeEnabledAsync();
        await Expect(Finish).ToBeEnabledAsync();
        await Expect(Caption).ToContainTextAsync("Додано колір");
        Assert.Null((await GetAsync(recipe.Id))!.LastBatch);

        await Finish.ClickAsync();
        await Close.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        var toast = Toast("Партію записано: 1 шт");
        await Expect(toast).ToBeVisibleAsync();
        await toast.GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await WaitAsync(async () => (await GetAsync(recipe.Id))!.LastBatch is null, "The batch was not taken back.");
    }

    [Fact]
    public async Task When_the_finished_screen_is_left_with_exit_or_back_Then_the_toast_is_shown_once()
    {
        var (_, _, pigment, _, recipe) = await FullSoapAsync("Вихід");
        var other = await FullSoapAsync("Назад");
        await OpenAsync("/soap");
        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Check(pigment.Name).ClickAsync();
        await Finish.ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Toast("Партію записано: 1 шт")).ToHaveCountAsync(1);
        await Page.WaitForTimeoutAsync(500); // a late duplicate would show up now
        await Expect(Toast("Партію записано: 1 шт")).ToHaveCountAsync(1);

        // Back from the finished screen: opened from the list, then the browser's Back.
        await Row(other.Recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{other.Recipe.Id}/brew$"));
        await Count.Locator("..").GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync(); // 2 pieces: not the earlier toast
        await Finish.ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");

        await Page.GoBackAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Toast("Партію записано: 2 шт")).ToHaveCountAsync(1);
        await Page.WaitForTimeoutAsync(500);
        await Expect(Toast("Партію записано: 2 шт")).ToHaveCountAsync(1);
        Assert.NotNull((await GetAsync(other.Recipe.Id))!.LastBatch);
    }

    [Fact]
    public async Task When_perfume_is_brewed_Then_the_bottle_is_drawn_and_the_finish_is_in_the_words_of_perfume()
    {
        var bottle = await Api.SaveAsync(Bottle(Unique("Ролер"), volume: 10));
        var perfume = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Аромат"), new RecipeItemDto(bottle.Id, 1)));
        await OpenAsync($"/perfume/recipes/{perfume.Id}/brew");

        await Expect(Art).ToHaveAttributeAsync("data-shape", "bottle");
        await Expect(Art).ToHaveAttributeAsync("data-on", ""); // the bottle is used up, so it appears when ticked
        await Check(bottle.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel");
        await Expect(Caption).ToContainTextAsync("Флакон на місці");

        await Finish.ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Caption).ToContainTextAsync("Парфуми готові");
    }

    /// <summary>A candle with every kind of ingredient: container, wick, wax, dye, fragrance, decor and a label.</summary>
    private async Task<(IngredientDto[] Items, RecipeDto Recipe)> FullCandleAsync(string name, bool withWick = true)
    {
        var jar = await Api.SaveAsync(Container(Unique("Склянка"), grams: 170));
        var wick = await Api.SaveAsync(CandleItem(CategoryKey.Wick, Unique("Ґніт"), MeasureUnit.Piece));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var dye = await Api.SaveAsync(CandleItem(CategoryKey.Dye, Unique("Барвник"), MeasureUnit.Gram, 0.5m));
        var scent = await Api.SaveAsync(CandleItem(CategoryKey.Fragrance, Unique("Запашка"), MeasureUnit.Gram, 14));
        var decor = await Api.SaveAsync(CandleItem(CategoryKey.Decor, Unique("Сухоцвіти"), MeasureUnit.Gram));
        var label = await Api.SaveAsync(CandleItem(CategoryKey.Packaging, Unique("Етикетка"), MeasureUnit.Piece));
        IngredientDto[] all = withWick ? [jar, wick, wax, dye, scent, decor, label] : [jar, wax, dye, scent, decor, label];
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique(name),
            [.. all.Select(i => new RecipeItemDto(i.Id, i.Category == CategoryKey.Wax ? 170 : i.TypicalAmount))]));
        return (all, recipe);
    }

    [Fact]
    public async Task When_a_candle_is_made_Then_the_jar_is_drawn_from_the_first_tick_and_the_candle_lights_when_the_batch_is_recorded()
    {
        var (all, recipe) = await FullCandleAsync("Лавандова");
        await OpenAsync("/candle");

        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = $"Виготовити: {recipe.Name}" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/candle/recipes/{recipe.Id}/brew$"));
        await Expect(Page.Locator(".brew-title")).ToHaveTextAsync("Виготовлення" + recipe.Name);
        await Expect(Art).ToHaveAttributeAsync("data-shape", "jar");
        await Expect(Art).ToHaveAttributeAsync("data-on", ""); // the container is on the checklist: no jar until it is ticked
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Додано 0 з 7");
        await Expect(Finish).ToHaveTextAsync(new Regex("Партію виготовлено"));

        var expected = new Dictionary<CategoryKey, (string On, string Caption)>
        {
            [CategoryKey.Container] = ("vessel", "Ємність на місці"),
            [CategoryKey.Wick] = ("vessel wick", "Ґніт закріплено"),
            [CategoryKey.Wax] = ("vessel wick fill", "Віск залито"),
            [CategoryKey.Dye] = ("vessel wick fill tint", "Віск забарвлено"),
            [CategoryKey.Fragrance] = ("vessel wick fill tint scent", "Додано аромат"),
            [CategoryKey.Decor] = ("vessel wick fill tint scent decor", "Декор на поверхні"),
            [CategoryKey.Packaging] = ("vessel wick fill tint scent decor wrap", "Пакування готове"),
        };
        foreach (var item in all)
        {
            await Check(item.Name).ClickAsync();
            await Expect(Art).ToHaveAttributeAsync("data-on", expected[item.Category].On);
            await Expect(Caption).ToContainTextAsync(expected[item.Category].Caption);
        }
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Усе додано");
        await Expect(Art).ToHaveAttributeAsync("data-finished", "false");

        await Finish.ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Caption).ToContainTextAsync("Свічка готова");
        await Expect(Page.Locator(".brew-art .art-light")).ToHaveCSSAsync("opacity", "1");
        await Expect(Close).ToBeVisibleAsync();
        await Close.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/candle$"));
        await Expect(Toast("Партію записано: 1 шт")).ToBeVisibleAsync();
        await Expect(Row(recipe.Name).Locator(".row-desc")).ToHaveTextAsync("Виготовляли сьогодні · 1 шт");
        Assert.Equal(1, (await GetAsync(recipe.Id))!.LastBatch?.Pieces);
    }

    [Fact]
    public async Task When_a_candle_has_no_wick_Then_the_finished_jar_is_not_lit()
    {
        var (_, recipe) = await FullCandleAsync("Без ґноту", withWick: false);
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce }); // no transition: the opacity is final at once
        await OpenAsync($"/candle/recipes/{recipe.Id}/brew");

        await Finish.ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Art).Not.ToHaveAttributeAsync("data-on", new Regex("wick"));
        await Expect(Page.Locator(".brew-art .art-light")).ToHaveCSSAsync("opacity", "0");
    }

    [Fact]
    public async Task When_motion_is_reduced_Then_a_finished_candle_with_a_wick_is_lit_without_a_flicker()
    {
        var (_, recipe) = await FullCandleAsync("Без руху");
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await OpenAsync($"/candle/recipes/{recipe.Id}/brew");

        await Finish.ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Page.Locator(".brew-art .art-light")).ToHaveCSSAsync("opacity", "1");
        await Expect(Page.Locator(".brew-art .art-flame")).ToHaveCSSAsync("animation-name", "none");
    }

    /// <summary>Delays the DELETE of a batch (the undo) so the test can act while it is in flight.</summary>
    private Task DelayUndoAsync(int ms) => Page.RouteAsync("**/api/recipes/*/batches/*", async route =>
    {
        if (route.Request.Method == "DELETE") await Task.Delay(ms);
        await route.ContinueAsync();
    });

    [Fact]
    public async Task When_done_is_pressed_while_the_undo_is_in_flight_Then_nothing_closes_and_no_toast_is_shown()
    {
        var (_, _, pigment, _, recipe) = await FullSoapAsync("Undo в польоті");
        await OpenAsync("/soap");
        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Check(pigment.Name).ClickAsync();
        await Finish.ClickAsync();
        await Expect(Close).ToBeEnabledAsync();
        await DelayUndoAsync(1500);

        await Undo.ClickAsync();
        await Expect(Close).ToBeDisabledAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync(); // does nothing meanwhile

        await Expect(Finish).ToBeEnabledAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/brew$"));
        await Expect(Toast("Партію записано")).ToHaveCountAsync(0);
        Assert.Null((await GetAsync(recipe.Id))!.LastBatch);
    }

    [Fact]
    public async Task When_back_is_pressed_while_the_undo_is_in_flight_Then_a_successful_undo_shows_no_toast()
    {
        var (_, _, pigment, _, recipe) = await FullSoapAsync("Назад в польоті");
        await OpenAsync("/soap");
        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Check(pigment.Name).ClickAsync();
        await Finish.ClickAsync();
        await Expect(Close).ToBeEnabledAsync();
        await DelayUndoAsync(1000);

        await Undo.ClickAsync();
        await Page.GoBackAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await WaitAsync(async () => (await GetAsync(recipe.Id))!.LastBatch is null, "The batch was not taken back.");
        await Page.WaitForTimeoutAsync(500);
        await Expect(Toast("Партію записано")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_the_batch_is_being_recorded_Then_the_count_and_ticks_are_locked_and_the_toast_matches_the_server()
    {
        var (_, _, pigment, _, recipe) = await FullSoapAsync("Фіксація");
        await OpenAsync("/soap");
        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Check(pigment.Name).ClickAsync();
        await Page.RouteAsync("**/api/recipes/*/batches/*", async route =>
        {
            await Task.Delay(1000);
            await route.ContinueAsync();
        });

        await Finish.ClickAsync();

        await Expect(Count).ToBeDisabledAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Більше" })).ToBeDisabledAsync();
        await Expect(Check(pigment.Name)).ToBeDisabledAsync();
        await Expect(Close).ToBeEnabledAsync();
        await Close.ClickAsync();
        await Expect(Toast("Партію записано: 1 шт")).ToBeVisibleAsync();
        Assert.Equal(1, (await GetAsync(recipe.Id))!.LastBatch?.Pieces);
    }

    [Fact]
    public async Task When_the_footer_swaps_Then_the_new_buttons_are_disabled_for_a_moment_and_then_enabled()
    {
        var (_, _, pigment, _, recipe) = await FullSoapAsync("Подвійний тап");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(pigment.Name).ClickAsync();
        // Watch the DOM: the disabled window is short, polling could miss it.
        await Page.EvaluateAsync(@"() => {
            window.__seen = { close: false, undo: false, done: false };
            new MutationObserver(() => {
                const close = document.querySelector('.brew-close'), undo = document.querySelector('.brew-undo'), done = document.querySelector('.brew-done');
                if (close && close.disabled) window.__seen.close = true;
                if (undo && undo.disabled) window.__seen.undo = true;
                if (done && done.disabled && !done.getAttribute('aria-busy')?.includes('true')) window.__seen.done = true;
            }).observe(document.body, { subtree: true, childList: true, attributes: true });
        }");

        await Finish.ClickAsync();
        await Expect(Close).ToBeEnabledAsync();
        await Expect(Undo).ToBeEnabledAsync();
        Assert.True(await Page.EvaluateAsync<bool>("window.__seen.close && window.__seen.undo"), "The footer's buttons were never disabled.");

        await Undo.ClickAsync();
        await Expect(Finish).ToBeEnabledAsync();
        Assert.True(await Page.EvaluateAsync<bool>("window.__seen.done"), "«Партію зварено» was never disabled after the swap.");
    }

    private async Task WaitForStockAsync(Guid id, bool inStock) =>
        await WaitAsync(async () => (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!
            .Single(i => i.Id == id).InStock == inStock, $"The ingredient's stock did not become {inStock}.");

    private static async Task WaitAsync(Func<Task<bool>> condition, string message)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail(message);
            await Task.Delay(200);
        }
    }
}
