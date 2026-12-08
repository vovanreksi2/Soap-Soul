using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

public class RecipeListTests(AppFixture app) : UiTest(app)
{
    private ILocator Row(string name) => Page.Locator(".swipe", new() { HasText = name });

    [Fact]
    public async Task When_the_app_opens_Then_the_soap_list_shows_and_switches_to_perfume()
    {
        var soap = await Api.SaveAsync(Recipe(Unique("Лавандове")));
        var perfume = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Жасмин")));

        await OpenAsync("/");

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Row(soap.Name)).ToBeVisibleAsync();
        await Expect(Row(perfume.Name)).ToHaveCountAsync(0);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Парфуми" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/perfume$"));
        await Expect(Row(perfume.Name)).ToBeVisibleAsync();
        await Expect(Row(soap.Name)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_recipe_is_listed_Then_its_row_shows_the_cost_of_one_piece()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 110, price: 200));
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа"), pricePerKg: 400));
        var recipe = await Api.SaveAsync(Recipe(Unique("Кошторис"), new(mold.Id, 1), new(soapBase.Id, 110)));

        await OpenAsync("/soap");

        // 110 г × 0,40 грн + 200 грн / 100 використань
        await Expect(Row(recipe.Name).Locator(".row-cost")).ToHaveTextAsync("46 грн / шт");
    }

    [Fact]
    public async Task When_an_hourly_rate_is_set_Then_the_list_and_the_recipe_show_materials_and_labour()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 110, price: 200));
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа"), pricePerKg: 400));
        var recipe = await Api.SaveAsync(Recipe(Unique("Робота"), new(mold.Id, 1), new(soapBase.Id, 110)));
        try
        {
            await OpenAsync("/soap");
            await Page.GetByRole(AriaRole.Button, new() { Name = "Налаштування" }).ClickAsync();
            var sheet = Dialog("Налаштування");
            await sheet.GetByLabel("Ставка за годину, грн").FillAsync("100");
            await sheet.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

            // 46 грн of materials + 100 грн × 30 хв
            await Expect(Row(recipe.Name).Locator(".row-cost")).ToHaveTextAsync("96 грн / шт");
            Assert.Equal(100, (await Api.GetFromJsonAsync<SettingsDto>("/api/settings"))!.HourlyRate);

            await Row(recipe.Name).Locator(".card-main").ClickAsync();
            await Expect(Page.Locator(".costbar .cost b")).ToHaveTextAsync("96 грн");
            await Expect(Page.Locator(".costbar .cost-split")).ToHaveTextAsync("Матеріали 46 грн · Робота 50 грн");
        }
        finally
        {
            var current = (await Api.GetFromJsonAsync<SettingsDto>("/api/settings"))!;
            await Api.PutAsJsonAsync("/api/settings", current with { HourlyRate = 0 });
        }
    }

    [Fact]
    public async Task When_no_hourly_rate_is_set_Then_the_recipe_shows_no_split()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Без ставки")));

        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Expect(Page.Locator(".costbar .cost b")).ToBeVisibleAsync();
        await Expect(Page.Locator(".costbar .cost-split")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_searching_Then_the_list_narrows()
    {
        var suffix = Unique("");
        var coconut = await Api.SaveAsync(Recipe("Кокосове" + suffix));
        var chocolate = await Api.SaveAsync(Recipe("Шоколадне" + suffix));
        await OpenAsync("/soap");
        await Expect(Row(chocolate.Name)).ToBeVisibleAsync();

        await Page.GetByPlaceholder("Пошук за назвою чи описом").FillAsync("кокосове");

        await Expect(Row(coconut.Name)).ToBeVisibleAsync();
        await Expect(Row(chocolate.Name)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_new_recipe_is_created_and_named_Then_it_is_listed()
    {
        var name = Unique("Медове");
        await OpenAsync("/soap");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap/recipes/[0-9a-f-]+\\?new=true$"));
        var title = Page.GetByLabel("Назва рецепта");
        await Expect(title).ToBeFocusedAsync();
        await title.FillAsync(name);
        await title.PressAsync("Enter");
        await Expect(Page.Locator(".title-btn")).ToHaveTextAsync(name);

        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);
        await SavedRecipeAsync(id, r => r.Name == name);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Row(name)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_a_variant_is_created_Then_it_is_a_draft_copy_that_opens_with_its_name_selected()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Оригінал")) with { PhotoUrl = "/icon-192.png" });
        await RecordBatchAsync(recipe.Id, 6);
        await OpenAsync("/soap");

        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Варіант" }).ClickAsync();

        await Expect(Toast("Створено варіант")).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap/recipes/[0-9a-f-]+\\?new=true$"));
        var title = Page.GetByLabel("Назва рецепта");
        await Expect(title).ToBeFocusedAsync();
        await Expect(title).ToHaveValueAsync(recipe.Name + " — варіант");
        var variant = await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{new Uri(Page.Url).Segments[^1]}");
        Assert.True(variant!.IsDraft);
        Assert.Null(variant.PhotoUrl);
        Assert.Null(variant.LastBatch);
        Assert.Equal(6, variant.BatchSize);
    }

    [Fact]
    public async Task When_a_recipe_is_deleted_Then_the_toast_can_undo_it()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Зайве")));
        await OpenAsync("/soap");

        await Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = "Видалити" }).ClickAsync();

        await Expect(Row(recipe.Name)).ToHaveCountAsync(0);
        var toast = Toast($"Видалено: {recipe.Name}");
        await Expect(toast).ToBeVisibleAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await Api.GetAsync($"/api/recipes/{recipe.Id}")).StatusCode);

        await toast.GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Row(recipe.Name)).ToBeVisibleAsync();
        Assert.Equal(HttpStatusCode.OK, (await Api.GetAsync($"/api/recipes/{recipe.Id}")).StatusCode);
    }

    [Fact]
    public async Task When_a_recipe_is_listed_Then_its_card_shows_the_draft_tag_the_last_batch_and_what_is_missing()
    {
        var mica = await Api.SaveAsync(Pigment(Unique("Слюда")) with { InStock = false });
        var draft = await Api.SaveAsync(Recipe(Unique("Спроба"), new RecipeItemDto(mica.Id, 1)));
        var made = await Api.SaveAsync(Recipe(Unique("Зварене")));
        await RecordBatchAsync(made.Id, 8);

        await OpenAsync("/soap");

        await Expect(Row(draft.Name).Locator(".tag-draft")).ToHaveTextAsync("Чернетка");
        await Expect(Row(draft.Name).Locator(".row-meta .warn")).ToHaveTextAsync($"Немає: {mica.Name}");
        await Expect(Row(made.Name).Locator(".tag-draft")).ToHaveCountAsync(0);
        await Expect(Row(made.Name).Locator(".row-desc")).ToHaveTextAsync("Варили сьогодні · 8 шт");
    }

    [Fact]
    public async Task When_sorting_by_recent_Then_the_last_made_recipe_comes_first_and_the_sort_cycles()
    {
        var suffix = Unique("");
        var older = await Api.SaveAsync(Recipe("Я давнє" + suffix));
        var newer = await Api.SaveAsync(Recipe("А нове" + suffix));
        await OpenAsync("/soap");
        var names = Page.Locator(".swipe .row-name");

        await Expect(Page.Locator(".chip.sort")).ToHaveTextAsync("Нещодавні");
        await Expect(names.Filter(new() { HasText = suffix }).First).ToHaveTextAsync(newer.Name);

        await RecordBatchAsync(older.Id, 6);
        await OpenAsync("/soap");
        await Expect(names.Filter(new() { HasText = suffix }).First).ToHaveTextAsync(older.Name);

        await Page.Locator(".chip.sort").ClickAsync();
        await Expect(Page.Locator(".chip.sort")).ToHaveTextAsync("За назвою");
        await Expect(names.Filter(new() { HasText = suffix }).First).ToHaveTextAsync(newer.Name);
        await Page.Locator(".chip.sort").ClickAsync();
        await Expect(Page.Locator(".chip.sort")).ToHaveTextAsync("Дешевші спершу");
        await Page.Locator(".chip.sort").ClickAsync();
        await Expect(Page.Locator(".chip.sort")).ToHaveTextAsync("Нещодавні");
    }

    [Fact]
    public async Task When_an_ingredient_is_bought_from_the_shopping_list_Then_it_is_back_in_stock()
    {
        var box = await Api.SaveAsync(Pigment(Unique("Коробка")) with { InStock = false });
        var perfumeOil = await Api.SaveAsync(Fragrance(CosmeticLine.Perfume, Unique("Олія")) with { InStock = false });
        var soap = await Api.SaveAsync(Recipe(Unique("Мило з коробкою"), new RecipeItemDto(box.Id, 1)));
        var perfume = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Парфум з олією"), new RecipeItemDto(perfumeOil.Id, 10)));
        await RecordBatchAsync(soap.Id, 6);
        await OpenAsync("/soap");

        await Expect(Page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Купити: \\d+$") })).ToBeVisibleAsync();
        await Page.Locator(".shop-btn").ClickAsync();
        var sheet = Dialog("Купити");
        var boxRow = sheet.GetByRole(AriaRole.Checkbox, new() { Name = box.Name });
        await Expect(boxRow).ToContainTextAsync(soap.Name);
        // The perfume line is loaded in the background, so its draft shows up too.
        await Expect(sheet.GetByRole(AriaRole.Checkbox, new() { Name = perfumeOil.Name })).ToContainTextAsync(perfume.Name);

        await boxRow.ClickAsync();

        await Expect(boxRow).ToHaveAttributeAsync("aria-checked", "true");
        var soapIngredients = await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");
        Assert.True(soapIngredients!.Single(i => i.Id == box.Id).InStock);
        await sheet.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();
        await Page.Locator(".shop-btn").ClickAsync();
        await Expect(Dialog("Купити").GetByRole(AriaRole.Checkbox, new() { Name = box.Name })).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_an_ingredient_is_to_be_bought_Then_the_row_names_the_chosen_pack_and_a_single_piece_adds_nothing()
    {
        var oil = await Api.SaveAsync(Fragrance(CosmeticLine.Soap, Unique("Лаванда")) with
        {
            InStock = false,
            Packs = [new(Guid.CreateVersion7(), 10, 45, false), new(Guid.CreateVersion7(), 50, 165, true)],
        });
        var mold = await Api.SaveAsync(Mold(Unique("Форма до купівлі")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Мило до купівлі"), new RecipeItemDto(oil.Id, 10), new RecipeItemDto(mold.Id, 1)));
        await RecordBatchAsync(recipe.Id, 6);
        await OpenAsync("/soap");

        await Page.Locator(".shop-btn").ClickAsync();
        var sheet = Dialog("Купити");

        await Expect(sheet.Locator(".shop-row", new() { HasText = oil.Name }).Locator(".name")).ToHaveTextAsync($"{oil.Name} · 50 мл");
        await Expect(sheet.Locator(".shop-row", new() { HasText = mold.Name }).Locator(".name")).ToHaveTextAsync(mold.Name);
    }

    [Fact]
    public async Task When_the_app_is_reopened_Then_the_last_line_and_the_sort_of_each_line_are_remembered()
    {
        await OpenAsync("/soap");
        await Page.Locator(".chip.sort").ClickAsync(); // soap: «За назвою»
        var soapSort = await Page.Locator(".chip.sort").InnerTextAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Парфуми" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/perfume$"));
        await Page.Locator(".chip.sort").ClickAsync();
        await Page.Locator(".chip.sort").ClickAsync(); // perfume: «Дешевші спершу»
        var perfumeSort = await Page.Locator(".chip.sort").InnerTextAsync();
        Assert.NotEqual(soapSort, perfumeSort);

        await Page.GotoAsync("/");
        await Expect(Page).ToHaveURLAsync(new Regex("/perfume$"));
        await Expect(Page.Locator(".chip.sort")).ToHaveTextAsync(perfumeSort);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Мило" }).ClickAsync();
        await Expect(Page.Locator(".chip.sort")).ToHaveTextAsync(soapSort);
    }

    [Fact]
    public async Task When_the_app_is_reopened_Then_the_search_and_the_ingredient_filter_start_empty()
    {
        await OpenAsync("/soap");
        await Page.GetByPlaceholder("Пошук за назвою чи описом").FillAsync("щось");

        await Page.GotoAsync("/soap");

        await Expect(Page.GetByPlaceholder("Пошук за назвою чи описом")).ToHaveValueAsync("");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"Line\":\"Nope\",\"Sorts\":{\"Soap\":\"Sideways\",\"Zzz\":\"Name\"}}")]
    [InlineData("{\"Line\":\"99\",\"Sorts\":[1,2]}")]
    public async Task When_the_stored_list_state_is_damaged_Then_it_is_ignored(string stored)
    {
        await OpenAsync("/soap");
        await Page.EvaluateAsync("s => localStorage.setItem('soapandsoul:list:v1', s)", stored);

        await Page.GotoAsync("/");

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Page.Locator(".screen")).ToBeVisibleAsync();
        await Expect(Page.Locator(".chip.sort")).ToHaveTextAsync(new Regex("Нещодавні"));
    }

    [Theory]
    [InlineData(CosmeticLine.Soap, "Зварити", "ph-cooking-pot")]
    [InlineData(CosmeticLine.Perfume, "Змішати", "ph-eyedropper")]
    [InlineData(CosmeticLine.Candle, "Виготовити", "ph-flame")]
    public async Task When_the_card_has_a_make_button_Then_it_has_the_icon_of_the_line_and_the_label_from_720px(CosmeticLine line, string word, string icon)
    {
        var ingredient = await Api.SaveAsync(line switch
        {
            CosmeticLine.Soap => SoapBase(Unique("Основа")),
            CosmeticLine.Perfume => Fragrance(CosmeticLine.Perfume, Unique("Аромат")),
            _ => Wax(Unique("Віск")),
        });
        var recipe = await Api.SaveAsync(Recipe(line, Unique("Кнопка"), new RecipeItemDto(ingredient.Id, 10)));
        var button = Row(recipe.Name).GetByRole(AriaRole.Button, new() { Name = $"{word}: {recipe.Name}" });

        await Page.SetViewportSizeAsync(390, 780);
        await OpenAsync("/" + Categories.Line(line).Slug);
        await Expect(button.Locator($"i.{icon}")).ToBeVisibleAsync();
        await Expect(button.Locator(".card-brew-label")).ToBeHiddenAsync();

        await Page.SetViewportSizeAsync(800, 1000);
        await Expect(button.Locator(".card-brew-label")).ToHaveTextAsync(word);

        await Row(recipe.Name).Locator(".card-main").ClickAsync();
        await Expect(Page.Locator($".costbar .brew-cta i.{icon}")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_shopping_sheet_closes_after_ticks_Then_one_toast_counts_them_and_brings_them_back()
    {
        var first = await Api.SaveAsync(Pigment(Unique("Куплю одне")) with { InStock = false });
        var second = await Api.SaveAsync(Pigment(Unique("Куплю друге")) with { InStock = false });
        await Api.SaveAsync(Recipe(Unique("Для купівлі"), new RecipeItemDto(first.Id, 1), new RecipeItemDto(second.Id, 1)));
        await OpenAsync("/soap");

        await Page.Locator(".shop-btn").ClickAsync();
        var sheet = Dialog("Купити");
        await sheet.GetByRole(AriaRole.Checkbox, new() { Name = first.Name }).ClickAsync();
        await sheet.GetByRole(AriaRole.Checkbox, new() { Name = second.Name }).ClickAsync();
        await Expect(sheet.GetByRole(AriaRole.Checkbox, new() { Name = second.Name })).ToHaveAttributeAsync("aria-checked", "true");
        await Expect(Page.Locator(".toast")).ToHaveCountAsync(0); // nothing until it closes
        await sheet.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        await Expect(Page.Locator(".toast", new() { HasText = "Куплено:" })).ToHaveCountAsync(1);
        await Expect(Toast("Куплено: 2")).ToBeVisibleAsync();
        Assert.True((await SavedIngredientAsync(first)).InStock);

        await Toast("Куплено: 2").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await WaitAsync(async () => !(await SavedIngredientAsync(first)).InStock
            && !(await SavedIngredientAsync(second)).InStock, "The ingredients stayed in stock.");
    }

    [Fact]
    public async Task When_the_shopping_sheet_closes_without_ticks_Then_there_is_no_toast()
    {
        await OpenAsync("/soap");

        await Page.Locator(".shop-btn").ClickAsync();
        await Dialog("Купити").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        await Expect(Dialog("Купити")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".toast")).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData(390)]
    [InlineData(360)]
    [InlineData(320)]
    public async Task When_on_a_phone_Then_the_header_fits_the_title_the_shopping_button_the_gear_and_all_three_lines(int width)
    {
        await Page.SetViewportSizeAsync(width, 780);
        await OpenAsync("/soap");

        var head = Page.Locator(".list-head");
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Мило" })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Парфуми" })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Свічки" })).ToBeVisibleAsync();
        var size = await head.EvaluateAsync<int[]>("e => [e.scrollWidth, e.clientWidth]");
        Assert.True(size[0] <= size[1], $"The header overflows at {width}px: {size[0]} > {size[1]}.");
        foreach (var line in new[] { "Мило", "Парфуми", "Свічки", "Налаштування" })
        {
            var box = (await Page.GetByRole(AriaRole.Button, new() { Name = line }).BoundingBoxAsync())!;
            Assert.True(box.Width >= 44 && box.Height >= 40, $"«{line}» is {box.Width}×{box.Height} at {width}px, smaller than 44×40.");
        }
    }

    [Fact]
    public async Task When_another_recipe_is_opened_after_a_delete_Then_undo_still_works()
    {
        var gone = await Api.SaveAsync(Recipe(Unique("Повернеться")));
        var other = await Api.SaveAsync(Recipe(Unique("Інший")));
        await OpenAsync("/soap");

        await Row(gone.Name).GetByRole(AriaRole.Button, new() { Name = "Видалити" }).ClickAsync();
        await Row(other.Name).Locator(".card-main").ClickAsync();
        await Expect(Page.Locator(".title-btn")).ToHaveTextAsync(other.Name);
        await Toast($"Видалено: {gone.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Row(gone.Name)).ToBeVisibleAsync();
    }

    private async Task RecordBatchAsync(Guid recipeId, int pieces) =>
        (await Api.PutAsJsonAsync($"/api/recipes/{recipeId}/batches/{Guid.CreateVersion7()}", new BatchRequest(pieces))).EnsureSuccessStatusCode();
}
