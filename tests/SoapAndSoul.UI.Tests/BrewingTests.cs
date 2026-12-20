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
    public async Task When_additional_materials_are_in_the_batch_Then_they_are_counted_per_piece_and_nothing_is_drawn()
    {
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var luffa = await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.AdditionalMaterials, Unique("Люфа"), MeasureUnit.Piece, 1, Packs(10, 150), null, 1, null));
        var recipe = await Api.SaveAsync(Recipe(Unique("З люфою"), new RecipeItemDto(soapBase.Id, 100), new RecipeItemDto(luffa.Id, 1)) with { BatchSize = 4 });
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        var row = Page.Locator(".brew-row", new() { HasText = luffa.Name });
        await Expect(row).ToContainTextAsync("4 шт");
        await Expect(row).ToContainTextAsync("1 шт × 4");
        await Expect(row).Not.ToContainTextAsync("на партію");
        await Expect(Page.GetByText("Собівартість партії 220 грн").First).ToBeVisibleAsync(); // 4 × (40 + 15)

        await Count.FillAsync("10");
        await Count.PressAsync("Tab");
        await Expect(row).ToContainTextAsync("1 шт × 10");
        await Expect(Page.GetByText("Собівартість партії 550 грн").First).ToBeVisibleAsync();

        await Check(luffa.Name).ClickAsync();
        await Expect(Caption).ToContainTextAsync("Додаткові матеріали на місці");
        await Expect(Art).ToHaveAttributeAsync("data-on", ""); // nothing is drawn for them
    }

    [Fact]
    public async Task When_a_consumable_is_in_the_batch_Then_it_is_one_row_per_batch_and_its_cost_does_not_grow_with_the_count()
    {
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var gloves = await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.Tools, Unique("Рукавички"), MeasureUnit.Pair, 2, Packs(100, 250), null, 1, null));
        var recipe = await Api.SaveAsync(Recipe(Unique("З рукавичками"), new RecipeItemDto(soapBase.Id, 100), new RecipeItemDto(gloves.Id, 2)) with { BatchSize = 4 });
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        var row = Page.Locator(".brew-row", new() { HasText = gloves.Name });
        await Expect(row).ToContainTextAsync("2 пар");
        await Expect(row).ToContainTextAsync("на партію");
        await Expect(row).Not.ToContainTextAsync("× 4");
        await Expect(Page.GetByText("Собівартість партії 165 грн").First).ToBeVisibleAsync(); // 4 × 40 + 2 пар × 2,50

        await Count.FillAsync("10");
        await Count.PressAsync("Tab");
        await Expect(row).ToContainTextAsync("2 пар");
        await Expect(Page.GetByText("Собівартість партії 405 грн").First).ToBeVisibleAsync(); // 10 × 40 + 5, not 10 × 41,25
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

        // Recording closes the screen at once: back to the list, with the toast.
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
    public async Task When_an_ingredient_runs_out_Then_it_is_put_to_order_and_the_mold_is_not_on_the_checklist()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Квадрат"), capacity: 100));
        var pigment = await Api.SaveAsync(Pigment(Unique("Індиго")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Квадратне"), new RecipeItemDto(mold.Id, 1), new RecipeItemDto(pigment.Id, 3)));
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        await Expect(Page.Locator(".reusable")).ToHaveTextAsync($"Форма: {mold.Name} · 100 г на 1 шт");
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

        var toast = Toast("Партію записано: 1 шт");
        await Expect(toast).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await toast.GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        // Had the retry recorded a second batch, undoing one would leave the other.
        await WaitAsync(async () => (await GetAsync(recipe.Id))!.LastBatch is null, "The batch was recorded twice.");
        await Expect(Page.Locator(".recipe-status.is-draft")).ToHaveTextAsync("Чернетка до першої партії");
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
        await Expect(Page.Locator(".recipe-status")).ToContainTextAsync("Варили сьогодні · 1 шт");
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
        await Expect(Caption).ToContainTextAsync("Додано барвник");

        await Check(fragrance.Name).ClickAsync();
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel tint scent");
        await Expect(Caption).ToContainTextAsync("Додано запашку");

        await Check(soapBase.Name).ClickAsync(); // the last tick: the finished piece shows at once
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel fill tint scent");
        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Caption).ToContainTextAsync("Мило готове");
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Усе додано");
        await Expect(Caption).ToContainTextAsync("Залишилось натиснути «Партію зварено»");

        await Check(soapBase.Name).ClickAsync(); // un-ticked: the normal picture, the caption falls back to the count
        await Expect(Art).ToHaveAttributeAsync("data-finished", "false");
        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel tint scent");
        await Expect(Caption).ToContainTextAsync("Додано 2 з 3");
        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Додано 2 з 3");
        await Expect(Page.Locator(".brew-foot .bar")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_perfume_is_brewed_Then_the_bottle_is_drawn_and_the_finished_picture_is_in_the_words_of_perfume()
    {
        var bottle = await Api.SaveAsync(Bottle(Unique("Ролер"), volume: 10));
        var perfume = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Аромат"), new RecipeItemDto(bottle.Id, 1)));
        await OpenAsync($"/perfume/recipes/{perfume.Id}/brew");

        await Expect(Art).ToHaveAttributeAsync("data-shape", "bottle");
        await Expect(Art).ToHaveAttributeAsync("data-on", ""); // the bottle is used up, so it appears when ticked
        await Expect(Art).ToHaveAttributeAsync("data-finished", "false");

        await Check(bottle.Name).ClickAsync(); // the only ingredient: ticking it finishes the picture

        await Expect(Art).ToHaveAttributeAsync("data-on", "vessel");
        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Caption).ToContainTextAsync("Парфуми готові");
    }

    /// <summary>A candle with every kind of ingredient: container, wick, wax, dye, fragrance, gloves and a label.</summary>
    private async Task<(IngredientDto[] Items, RecipeDto Recipe)> FullCandleAsync(string name, bool withWick = true)
    {
        var jar = await Api.SaveAsync(Container(Unique("Склянка"), grams: 170));
        var wick = await Api.SaveAsync(CandleItem(CategoryKey.Wick, Unique("Ґніт"), MeasureUnit.Piece));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var dye = await Api.SaveAsync(CandleItem(CategoryKey.Dye, Unique("Барвник"), MeasureUnit.Gram, 0.5m));
        var scent = await Api.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Запашка"), MeasureUnit.Gram, 14));
        var gloves = await Api.SaveAsync(CandleItem(CategoryKey.Tools, Unique("Рукавички"), MeasureUnit.Pair));
        var label = await Api.SaveAsync(CandleItem(CategoryKey.Packaging, Unique("Етикетка"), MeasureUnit.Piece));
        IngredientDto[] all = withWick ? [jar, wick, wax, dye, scent, gloves, label] : [jar, wax, dye, scent, gloves, label];
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique(name),
            [.. all.Select(i => new RecipeItemDto(i.Id, i.Category == CategoryKey.Wax ? 170 : i.TypicalAmount))]));
        return (all, recipe);
    }

    [Fact]
    public async Task When_a_candle_is_made_Then_the_jar_is_drawn_from_the_first_tick_and_the_candle_lights_on_the_last_tick()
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
            [CategoryKey.CandleFragrance] = ("vessel wick fill tint scent", "Додано запашку"),
            [CategoryKey.Tools] = ("vessel wick fill tint scent", "Витратні матеріали напоготові"), // nothing drawn
            [CategoryKey.Packaging] = ("vessel wick fill tint scent wrap", "Пакування готове"),
        };
        foreach (var item in all[..^1])
        {
            await Check(item.Name).ClickAsync();
            await Expect(Art).ToHaveAttributeAsync("data-on", expected[item.Category].On);
            await Expect(Caption).ToContainTextAsync(expected[item.Category].Caption);
            await Expect(Art).ToHaveAttributeAsync("data-finished", "false");
        }

        await Check(all[^1].Name).ClickAsync(); // the last tick lights the candle

        await Expect(Page.Locator(".brew-foot .progress")).ToHaveTextAsync("Усе додано");
        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Caption).ToContainTextAsync("Свічка готова");
        await Expect(Page.Locator(".brew-art .art-light")).ToHaveCSSAsync("opacity", "1");
        // A candle has no weight (decision 18): the finish asks only for the time, and there is no «Разом».
        await Expect(Page.GetByLabel("Час партії", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Вага 1 шт")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".brew-count .totals")).ToHaveTextAsync(new Regex("^Собівартість партії"));

        await Finish.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/candle$"));
        await Expect(Toast("Партію записано: 1 шт")).ToBeVisibleAsync();
        await Expect(Row(recipe.Name).Locator(".row-desc")).ToHaveTextAsync("Виготовляли сьогодні · 1 шт");
        var made = (await GetAsync(recipe.Id))!;
        Assert.Equal(1, made.LastBatch?.Pieces);
        Assert.Null(made.Weight);
    }

    [Fact]
    public async Task When_a_candle_has_no_wick_Then_the_finished_jar_is_not_lit()
    {
        var (all, recipe) = await FullCandleAsync("Без ґноту", withWick: false);
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce }); // no transition: the opacity is final at once
        await OpenAsync($"/candle/recipes/{recipe.Id}/brew");

        foreach (var item in all) await Check(item.Name).ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Art).Not.ToHaveAttributeAsync("data-on", new Regex("wick"));
        await Expect(Page.Locator(".brew-art .art-light")).ToHaveCSSAsync("opacity", "0");
    }

    [Fact]
    public async Task When_motion_is_reduced_Then_a_finished_candle_with_a_wick_is_lit_without_a_flicker()
    {
        var (all, recipe) = await FullCandleAsync("Без руху");
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await OpenAsync($"/candle/recipes/{recipe.Id}/brew");

        foreach (var item in all) await Check(item.Name).ClickAsync();

        await Expect(Art).ToHaveAttributeAsync("data-finished", "true");
        await Expect(Page.Locator(".brew-art .art-light")).ToHaveCSSAsync("opacity", "1");
        await Expect(Page.Locator(".brew-art .art-flame")).ToHaveCSSAsync("animation-name", "none");
    }

    [Fact]
    public async Task When_the_batch_is_being_recorded_Then_the_count_and_ticks_are_locked_and_the_screen_closes_with_the_toast()
    {
        var (_, soapBase, pigment, fragrance, recipe) = await FullSoapAsync("Фіксація");
        await OpenAsync("/soap");
        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        foreach (var ingredient in new[] { soapBase, pigment, fragrance }) await Check(ingredient.Name).ClickAsync();
        await Page.RouteAsync("**/api/recipes/*/batches/*", async route =>
        {
            await Task.Delay(1000);
            await route.ContinueAsync();
        });

        await Finish.ClickAsync();

        await Expect(Count).ToBeDisabledAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Більше" })).ToBeDisabledAsync();
        await Expect(Check(pigment.Name)).ToBeDisabledAsync();
        await Expect(Page.GetByLabel("Час партії", new() { Exact = true })).ToBeDisabledAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Toast("Партію записано: 1 шт")).ToHaveCountAsync(1);
        Assert.Equal(1, (await GetAsync(recipe.Id))!.LastBatch?.Pieces);
    }

    [Fact]
    public async Task When_the_time_and_weight_fields_are_shown_Then_only_when_everything_is_ticked_and_recorded_into_the_recipe()
    {
        var (_, soapBase, pigment, fragrance, recipe) = await FullSoapAsync("Час і вага");
        recipe = await Api.SaveAsync(recipe with { Weight = 100, TimeMinutes = 30 });
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        var minutes = Page.GetByLabel("Час партії", new() { Exact = true });
        var weight = Page.GetByLabel("Вага 1 шт");

        await Expect(minutes).ToHaveCountAsync(0);
        await Check(soapBase.Name).ClickAsync();
        await Check(pigment.Name).ClickAsync();
        await Expect(minutes).ToHaveCountAsync(0); // one still to add
        await Check(fragrance.Name).ClickAsync();

        await Expect(minutes).ToBeVisibleAsync();
        await Expect(minutes).ToHaveValueAsync("0"); // the measured time, as in the title
        await Expect(weight).ToHaveValueAsync("100"); // the recipe's weight
        await minutes.FillAsync("25");
        await weight.FillAsync("95.5");
        await Finish.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        var saved = await GetAsync(recipe.Id);
        Assert.Equal(25, saved!.TimeMinutes);
        Assert.Equal(95.5m, saved.Weight);
        await Expect(Page.Locator(".metric").Nth(1).Locator(".metric-body > span")).ToHaveTextAsync("25 хв");

        await Toast("Партію записано: 1 шт").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await WaitAsync(async () => (await GetAsync(recipe.Id))! is { TimeMinutes: 30, Weight: 100, LastBatch: null }, "The recipe's time and weight were not restored.");
        await Expect(Page.Locator(".metric").Nth(1).Locator(".metric-body > span")).ToHaveTextAsync("30 хв"); // the open recipe screen follows
    }

    [Fact]
    public async Task When_not_everything_is_ticked_Then_the_measured_time_is_recorded_but_not_the_weight()
    {
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Не все");
        recipe = await Api.SaveAsync(recipe with { Weight = 100, TimeMinutes = 30 });
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(soapBase.Name).ClickAsync();

        await Finish.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        var saved = await GetAsync(recipe.Id);
        Assert.NotNull(saved!.LastBatch);
        Assert.Equal(1, saved.TimeMinutes); // the timer ran: at least a minute
        Assert.Equal(100, saved.Weight);
    }

    [Fact]
    public async Task When_the_timer_ran_and_not_everything_is_ticked_Then_the_measured_minutes_become_the_recipes_time()
    {
        await Page.Clock.InstallAsync();
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Час частково");
        recipe = await Api.SaveAsync(recipe with { Weight = 100, TimeMinutes = 30 });
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(soapBase.Name).ClickAsync();
        await Page.Clock.FastForwardAsync(12 * 60 * 1000);
        await Expect(Page.Locator(".brew-title small")).ToHaveTextAsync("Варіння · 12 хв");
        await Expect(Page.GetByLabel("Час партії", new() { Exact = true })).ToHaveCountAsync(0);

        await Finish.ClickAsync();

        await WaitAsync(async () => (await GetAsync(recipe.Id))! is { TimeMinutes: 12, Weight: 100, LastBatch: not null }, "The measured time was not recorded.");
    }

    [Fact]
    public async Task When_everything_is_ticked_Then_the_time_field_shows_the_same_minutes_as_the_title()
    {
        await Page.Clock.InstallAsync();
        var (_, soapBase, pigment, fragrance, recipe) = await FullSoapAsync("Те саме");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(soapBase.Name).ClickAsync();
        await Page.Clock.FastForwardAsync(7 * 60 * 1000);
        await Check(pigment.Name).ClickAsync();
        await Check(fragrance.Name).ClickAsync();

        await Expect(Page.Locator(".brew-title small")).ToHaveTextAsync("Варіння · 7 хв");
        await Expect(Page.GetByLabel("Час партії", new() { Exact = true })).ToHaveValueAsync("7");
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task When_everything_is_ticked_Then_the_time_and_weight_fields_stay_inside_the_count_card(int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        var (_, soapBase, pigment, fragrance, recipe) = await FullSoapAsync("Вмістилось");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        foreach (var ingredient in new[] { soapBase, pigment, fragrance }) await Check(ingredient.Name).ClickAsync();

        var measure = (await Page.Locator(".brew-measure").BoundingBoxAsync())!;
        var card = (await Page.Locator(".brew-count").BoundingBoxAsync())!;
        Assert.True(measure.X + measure.Width <= card.X + card.Width + 0.5, $"Measure ends at {measure.X + measure.Width}, the card at {card.X + card.Width}.");
        var weight = (await Page.GetByLabel("Вага 1 шт").BoundingBoxAsync())!;
        Assert.True(weight.X + weight.Width <= card.X + card.Width + 0.5, "The weight field is cut off.");
        var minutes = (await Page.GetByLabel("Час партії", new() { Exact = true }).BoundingBoxAsync())!;
        Assert.True(minutes.X + minutes.Width <= weight.X, "The two fields overlap.");
    }

    [Fact]
    public async Task When_the_timer_runs_Then_the_title_shows_the_minutes_in_the_words_of_the_line_and_it_pauses_while_hidden()
    {
        await Page.Clock.InstallAsync();
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Таймер");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        var title = Page.Locator(".brew-title small");
        await Expect(title).ToHaveTextAsync("Варіння"); // not started before the first tick

        await Check(soapBase.Name).ClickAsync();
        await Page.Clock.FastForwardAsync(12 * 60 * 1000);
        await Expect(title).ToHaveTextAsync("Варіння · 12 хв");

        // Hidden: the time that passes does not count.
        await SetVisibilityAsync("hidden");
        await Page.Clock.FastForwardAsync(30 * 60 * 1000);
        await SetVisibilityAsync("visible");
        await Page.Clock.FastForwardAsync(3 * 60 * 1000);

        await Expect(title).ToHaveTextAsync("Варіння · 15 хв");
    }

    [Fact]
    public async Task When_the_app_is_closed_while_brewing_Then_reopening_keeps_the_ticks_the_pieces_and_the_paused_timer()
    {
        await Page.Clock.InstallAsync();
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Відновити");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Count.Locator("..").GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        var pieces = await Count.InputValueAsync();
        await Check(soapBase.Name).ClickAsync();
        await Page.Clock.FastForwardAsync(7 * 60 * 1000);
        await Expect(Page.Locator(".brew-title small")).ToHaveTextAsync("Варіння · 7 хв");

        await Page.ReloadAsync();
        await Expect(Page.Locator(".screen")).ToBeVisibleAsync();

        await Expect(Check(soapBase.Name)).ToHaveAttributeAsync("aria-checked", "true");
        Assert.Equal(pieces, await Count.InputValueAsync());
        await Expect(Page.Locator(".brew-title small")).ToHaveTextAsync("Варіння · 7 хв");
    }

    [Theory]
    [InlineData("not json {")]
    [InlineData("[{\"RecipeId\":\"00000000-0000-0000-0000-000000000000\"}]")]
    [InlineData("[null, 5, \"x\"]")]
    public async Task When_the_stored_session_is_damaged_Then_it_is_ignored_and_brewing_starts_clean(string stored)
    {
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Пошкоджене");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Page.EvaluateAsync("s => localStorage.setItem('soapandsoul:brew:v1', s)", stored);

        await Page.ReloadAsync();
        await Expect(Page.Locator(".screen")).ToBeVisibleAsync();

        await Expect(Check(soapBase.Name)).ToHaveAttributeAsync("aria-checked", "false");
    }

    [Fact]
    public async Task When_the_stored_session_is_older_than_twelve_hours_Then_brewing_starts_over()
    {
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Давнє");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(soapBase.Name).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync(); // leaving pauses and stores the session
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Page.EvaluateAsync("""
            () => { const k = 'soapandsoul:brew:v1', list = JSON.parse(localStorage.getItem(k));
                    list.forEach(s => s.StartedAt = new Date(Date.now() - 13 * 3600 * 1000).toISOString());
                    localStorage.setItem(k, JSON.stringify(list)); }
            """);

        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        await Expect(Check(soapBase.Name)).ToHaveAttributeAsync("aria-checked", "false");
    }

    [Fact]
    public async Task When_the_batch_is_recorded_Then_nothing_is_kept_on_the_device()
    {
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Записане");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(soapBase.Name).ClickAsync();
        Assert.NotNull(await Page.EvaluateAsync<string?>("() => localStorage.getItem('soapandsoul:brew:v1')"));

        foreach (var box in await Page.GetByRole(AriaRole.Checkbox).AllAsync())
            if (await box.GetAttributeAsync("aria-checked") != "true") await box.ClickAsync();
        await Finish.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));

        Assert.Null(await Page.EvaluateAsync<string?>("() => localStorage.getItem('soapandsoul:brew:v1')"));
    }

    private Task SetVisibilityAsync(string state) => Page.EvaluateAsync(@"state => {
        Object.defineProperty(document, 'visibilityState', { get: () => state, configurable: true });
        document.dispatchEvent(new Event('visibilitychange'));
    }", state);

    [Fact]
    public async Task When_the_screen_is_closed_Then_the_timer_does_not_run_and_it_goes_on_when_reopened()
    {
        await Page.Clock.InstallAsync();
        var (_, soapBase, _, _, recipe) = await FullSoapAsync("Таймер закрито");
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");
        await Check(soapBase.Name).ClickAsync();
        await Page.Clock.FastForwardAsync(5 * 60 * 1000);
        await Expect(Page.Locator(".brew-title small")).ToHaveTextAsync("Варіння · 5 хв");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Page.Clock.FastForwardAsync(60 * 60 * 1000);
        await Page.Locator(".costbar").GetByRole(AriaRole.Button, new() { Name = "Зварити" }).ClickAsync();
        await Page.Clock.FastForwardAsync(2 * 60 * 1000);

        await Expect(Page.Locator(".brew-title small")).ToHaveTextAsync("Варіння · 7 хв");
    }

    /// <summary>Waits for the saved state: in stock, or to order (running out means «Треба замовити»).</summary>
    private async Task WaitForStockAsync(Guid id, bool inStock) =>
        await WaitAsync(async () => (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!
            .Single(i => i.Id == id) is var saved && saved.InStock == inStock && saved.ToOrder == !inStock,
            $"The ingredient did not become {(inStock ? "in stock" : "to order")}.");
}
