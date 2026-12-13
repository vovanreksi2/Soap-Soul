using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>«Комора» (/pantry): every ingredient of every line in one list, shaped like the recipe list (docs/design/ingredients-screen.md, «F»).</summary>
public class PantryTests(AppFixture app) : UiTest(app)
{
    private ILocator Item(string name) => Page.Locator(".pf-item", new() { HasText = name });

    private ILocator Search => Page.GetByPlaceholder("Пошук за назвою");

    private ILocator Sort => Page.Locator(".sort-btn .sort-cur");

    private ILocator Count => Page.Locator(".list-count");

    private ILocator Chip(string label) => Page.Locator(".pf-chips").GetByRole(AriaRole.Button, new() { Name = label, Exact = true });

    private ILocator Mark(string name) => Item(name).GetByRole(AriaRole.Button, new() { Name = "В наявності", Exact = true });

    private ILocator Main(string name) => Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private async Task RecordBatchAsync(Guid recipeId) =>
        (await Api.PutAsJsonAsync($"/api/recipes/{recipeId}/batches/{Guid.CreateVersion7()}", new BatchRequest(6))).EnsureSuccessStatusCode();

    private async Task<int[]> ColorAsync(string selector, string token) => await Page.EvaluateAsync<int[]>("""
        ([sel, token]) => {
          const el = document.querySelector(sel);
          const css = getComputedStyle(el).getPropertyValue(token).trim();
          const c = document.createElement('canvas'); c.width = c.height = 1;
          const x = c.getContext('2d', { willReadFrequently: true });
          x.fillStyle = '#000'; x.fillStyle = css; x.fillRect(0, 0, 1, 1);
          return Array.from(x.getImageData(0, 0, 1, 1).data).slice(0, 3);
        }
        """, new[] { selector, token });

    private async Task<string[]> NamesAsync() => await Page.Locator(".pf-item .pf-name").AllInnerTextsAsync() is { } names ? [.. names] : [];

    /// <summary>The names of the items in the list that carry <paramref name="mark"/> (the tests' own, among the shared database's).</summary>
    private async Task<string[]> NamesWithAsync(string mark) => [.. (await NamesAsync()).Where(n => n.Contains(mark))];

    [Fact]
    public async Task When_the_pantry_is_opened_from_the_recipe_list_Then_every_line_is_listed_and_back_returns_to_the_line_used_last()
    {
        var wax = await Api.SaveAsync(Wax(Unique("Віск комори")));
        var oil = await Api.SaveAsync(Fragrance(Unique("Запашка комори")));
        var bottle = await Api.SaveAsync(Bottle(Unique("Флакон комори")));
        await OpenAsync("/perfume");

        await Page.Locator(".list-foot").GetByRole(AriaRole.Link, new() { Name = "Комора" }).ClickAsync();
        await Search.FillAsync("комори");

        await Expect(Page).ToHaveURLAsync(new Regex("/pantry$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Комора" })).ToBeVisibleAsync();
        await Expect(Page.Locator(".lines .seg-btn.on")).ToHaveTextAsync("Усі");
        await Expect(Item(wax.Name)).ToBeVisibleAsync();
        await Expect(Item(oil.Name)).ToBeVisibleAsync();
        await Expect(Item(bottle.Name)).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/perfume$"));
    }

    [Fact]
    public async Task When_a_line_is_chosen_Then_the_address_keeps_it_over_a_reload_and_back_goes_to_that_line()
    {
        var wax = await Api.SaveAsync(Wax(Unique("Віск лінії")));
        var base_ = await Api.SaveAsync(SoapBase(Unique("Основа лінії")));
        await OpenAsync("/pantry");

        await Page.Locator(".lines").GetByRole(AriaRole.Button, new() { Name = "Свічки" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/pantry/candle$"));
        await Expect(Item(wax.Name)).ToBeVisibleAsync();
        await Expect(Item(base_.Name)).ToHaveCountAsync(0);

        await Page.ReloadAsync();
        await Expect(Page.Locator(".screen")).ToBeVisibleAsync();

        await Expect(Page.Locator(".lines .seg-btn.on")).ToHaveTextAsync("Свічки");
        await Expect(Item(wax.Name)).ToBeVisibleAsync();
        await Expect(Item(base_.Name)).ToHaveCountAsync(0);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/candle$"));
    }

    [Fact]
    public async Task When_the_line_is_unknown_Then_the_page_is_not_found()
    {
        await Page.GotoAsync("/pantry/nowhere");

        await Expect(Page.GetByText("Такої сторінки немає.")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_sort_is_changed_Then_missing_ingredients_come_first_by_default_and_the_choice_is_remembered()
    {
        var mark = Unique("Порядок");
        var owned = await Api.SaveAsync(Pigment("А " + mark));
        var missingDraft = await Api.SaveAsync(Pigment("Б чернетка " + mark) with { InStock = false });
        var missingMade = await Api.SaveAsync(Pigment("В рецепт " + mark) with { InStock = false });
        await Api.SaveAsync(Recipe(Unique("Чернетка"), new RecipeItemDto(missingDraft.Id, 1)));
        var made = await Api.SaveAsync(Recipe(Unique("Зварене"), new RecipeItemDto(missingMade.Id, 1)));
        await RecordBatchAsync(made.Id);
        await OpenAsync("/pantry");
        await Search.FillAsync(mark);

        await Expect(Sort).ToHaveTextAsync("Спершу немає");
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([missingMade.Name, missingDraft.Name, owned.Name]);

        await Sort.ClickAsync();
        await Expect(Sort).ToHaveTextAsync("За назвою");
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([owned.Name, missingDraft.Name, missingMade.Name]);

        await Page.ReloadAsync();
        await Expect(Sort).ToHaveTextAsync("За назвою");
        await Sort.ClickAsync();
        await Expect(Sort).ToHaveTextAsync("Спершу немає");
    }

    [Fact]
    public async Task When_a_recipe_needs_a_missing_ingredient_Then_the_row_says_for_how_many_recipes()
    {
        var oil = await Api.SaveAsync(Fragrance(Unique("Нестача")) with { InStock = false });
        var first = await Api.SaveAsync(Recipe(Unique("Перший"), new RecipeItemDto(oil.Id, 5)));
        await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Другий"), new RecipeItemDto(oil.Id, 5)));
        await RecordBatchAsync(first.Id);
        await OpenAsync("/pantry");

        var item = Item(oil.Name);
        await Expect(item.Locator(".pf-need-row")).ToHaveTextAsync("Немає · для 2 рецептів");
        await Expect(item.Locator(".pf-meta")).ToHaveTextAsync("Мило, Парфуми · 10 мл за 150 грн");
        await Page.SetViewportSizeAsync(800, 900);
        await Expect(item.Locator(".pf-flag")).ToHaveTextAsync("Немає");
        await Expect(item.Locator(".pf-need-tile")).ToHaveTextAsync("Для 2 рецептів");
        await Expect(item.Locator(".pf-need-row")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task When_the_line_is_chosen_Then_the_meta_names_only_the_pack_and_under_all_it_names_the_lines()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Мета")) with { Packs = Packs(10, 120) });
        await OpenAsync("/pantry");
        await Search.FillAsync(pigment.Name);
        await Expect(Item(pigment.Name).Locator(".pf-meta")).ToHaveTextAsync("Мило · 10 мл за 120 грн");

        await OpenAsync("/pantry/soap");
        await Search.FillAsync(pigment.Name);

        await Expect(Item(pigment.Name).Locator(".pf-meta")).ToHaveTextAsync("10 мл за 120 грн");
    }

    [Fact]
    public async Task When_categories_are_chosen_Then_the_list_narrows_and_all_clears_the_choice()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Барвник чипа")));
        var mold = await Api.SaveAsync(Mold(Unique("Форма чипа")));
        var oil = await Api.SaveAsync(EssentialOil(Unique("Олія чипа")));
        await OpenAsync("/pantry/soap");
        await Search.FillAsync("чипа");
        await Expect(Chip("Усі")).ToHaveAttributeAsync("aria-pressed", "true");

        await Chip("Барвник").ClickAsync();

        await Expect(Chip("Барвник")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Chip("Усі")).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Item(pigment.Name)).ToBeVisibleAsync();
        await Expect(Item(mold.Name)).ToHaveCountAsync(0);

        await Chip("Форма").ClickAsync();
        await Expect(Item(mold.Name)).ToBeVisibleAsync();
        await Expect(Item(pigment.Name)).ToBeVisibleAsync();
        await Expect(Item(oil.Name)).ToHaveCountAsync(0);

        await Chip("Усі").ClickAsync();
        await Expect(Chip("Барвник")).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Item(oil.Name)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_all_lines_are_shown_Then_categories_that_share_a_name_are_one_chip()
    {
        await OpenAsync("/pantry");

        var labels = await Page.Locator(".pf-chips .pf-chip").AllInnerTextsAsync();

        Assert.Equal(labels.Count, labels.Distinct().Count());
        Assert.Equal("Усі", labels[0].Trim());
        Assert.Equal(1, labels.Count(l => l.Trim() == "Запашка"));
        Assert.Equal(1 + Categories.Lines.SelectMany(l => l.Categories).Select(c => c.Label).Distinct().Count(), labels.Count);
    }

    [Fact]
    public async Task When_a_fragrance_is_shared_by_soap_and_perfume_Then_it_is_listed_once_under_all_with_both_lines()
    {
        var oil = await Api.SaveAsync(Fragrance(Unique("Спільна комори")));
        await OpenAsync("/pantry");
        await Search.FillAsync(oil.Name);

        await Expect(Item(oil.Name)).ToHaveCountAsync(1);
        await Expect(Item(oil.Name).Locator(".pf-meta")).ToContainTextAsync("Мило, Парфуми");
        await Expect(Page.Locator(".pf-item", new() { HasText = oil.Name }).Locator("..")).ToBeVisibleAsync();

        await OpenAsync("/pantry/perfume");
        await Search.FillAsync(oil.Name);
        await Expect(Item(oil.Name)).ToHaveCountAsync(1);
        await OpenAsync("/pantry/soap");
        await Search.FillAsync(oil.Name);
        await Expect(Item(oil.Name)).ToHaveCountAsync(1);
        await OpenAsync("/pantry/candle");
        await Search.FillAsync(oil.Name);
        await Expect(Item(oil.Name)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_an_ingredient_is_neither_in_stock_nor_used_Then_it_shows_only_in_a_search_under_the_reference()
    {
        var mark = Unique("Довідкова");
        var reference = await Api.SaveAsync(Pigment("Лише довідник " + mark) with { InStock = false });
        var owned = await Api.SaveAsync(Pigment("У наявності " + mark));
        await OpenAsync("/pantry");
        await Search.FillAsync("нема такого");
        await Expect(Page.Locator(".empty-note")).ToHaveTextAsync("Нічого не знайдено за «нема такого» ні в коморі, ні в довіднику.");
        await Expect(Count).ToContainTextAsync("Знайдено 0 з ");

        await Search.FillAsync(mark);

        await Expect(Item(owned.Name)).ToBeVisibleAsync();
        await Expect(Item(reference.Name)).ToBeVisibleAsync();
        await Expect(Page.Locator(".pf-group")).ToHaveTextAsync("З довідника");
        await Expect(Count).ToContainTextAsync("Знайдено 1 з "); // the pantry only: the reference match is not counted
        var names = await NamesWithAsync(mark);
        Assert.Equal([owned.Name, reference.Name], names);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Очистити пошук" }).ClickAsync();
        await Expect(Item(reference.Name)).ToHaveCountAsync(0);
        await Expect(Count).ToHaveTextAsync(new Regex(@"^\d+ інгредієнт"));
    }

    [Fact]
    public async Task When_the_pantry_holds_more_than_a_page_Then_show_more_adds_the_next_page_and_a_search_starts_again()
    {
        var mark = "п" + Guid.NewGuid().ToString("N")[..12];
        for (var i = 0; i < 62; i++) await Api.SaveAsync(Pigment($"{mark} {i:00}"));
        await OpenAsync("/pantry");

        await Search.FillAsync(mark);

        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(60);
        await Expect(Count).ToContainTextAsync("Знайдено 62 з ");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(62);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(0);

        await Search.FillAsync(mark + " 61");
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task When_the_row_at_the_edge_of_a_page_is_marked_Then_show_more_still_shows_every_ingredient_exactly_once()
    {
        var mark = "к" + Guid.NewGuid().ToString("N")[..12];
        for (var i = 0; i < 70; i++) await Api.SaveAsync(Pigment($"{mark} {i:00}"));
        await OpenAsync("/pantry");
        await Search.FillAsync(mark);
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(60);
        await Mark($"{mark} 59").ClickAsync(); // in no recipe: it leaves the pantry on the server and the rows after it move up
        await Expect(Toast($"Закінчилось: {mark} 59")).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();

        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(70);
        var names = await NamesWithAsync(mark);
        Assert.Equal(70, names.Distinct().Count());
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_shown_ingredient_is_deleted_Then_show_more_ends_without_losing_or_repeating_a_row()
    {
        var mark = "в" + Guid.NewGuid().ToString("N")[..12];
        for (var i = 0; i < 64; i++) await Api.SaveAsync(Pigment($"{mark} {i:00}"));
        await OpenAsync("/pantry");
        await Search.FillAsync(mark);
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(60);
        await Main($"{mark} 20").ClickAsync();
        await Dialog($"{mark} 20 · Барвник").GetByRole(AriaRole.Button, new() { Name = "Видалити інгредієнт" }).ClickAsync();
        await Expect(Item($"{mark} 20")).ToHaveCountAsync(0);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();

        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(63);
        var names = await NamesWithAsync(mark);
        Assert.Equal(63, names.Distinct().Count());
        Assert.DoesNotContain($"{mark} 20", names);
        Assert.Contains($"{mark} 63", names);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_page_fetched_before_a_stock_mark_arrives_after_it_Then_the_mark_is_not_taken_back()
    {
        var mark = "с" + Guid.NewGuid().ToString("N")[..12];
        var oil = await Api.SaveAsync(Pigment($"{mark} 1"));
        await OpenAsync("/pantry");
        await Search.FillAsync(mark);
        await Expect(Item(oil.Name)).ToBeVisibleAsync();
        var gate = new TaskCompletionSource();
        var hold = false;
        await Page.RouteAsync(new Regex(@"/api/ingredients\?"), async route =>
        {
            var response = await route.FetchAsync(); // the server reads now, before the mark
            if (hold) await gate.Task;
            await route.FulfillAsync(new() { Response = response });
        });
        hold = true;

        await Page.Locator(".sort-btn").ClickAsync(); // asks for the list again; the answer is held
        await Mark(oil.Name).ClickAsync();
        await Expect(Mark(oil.Name)).ToHaveAttributeAsync("aria-pressed", "false");
        var arrived = Page.WaitForResponseAsync(r => r.Url.Contains("/api/ingredients?") && r.Url.Contains("sort=name"));
        gate.SetResult();
        await arrived;
        await Page.WaitForTimeoutAsync(400);

        await Expect(Mark(oil.Name)).ToHaveAttributeAsync("aria-pressed", "false");
        Assert.False((await SavedIngredientAsync(oil)).InStock);
    }

    [Fact]
    public async Task When_the_search_is_typed_Then_one_request_is_sent_after_a_pause_and_a_slower_answer_never_replaces_a_newer_one()
    {
        var mark = Unique("Пауза");
        await Api.SaveAsync(Pigment(mark));
        var requests = new List<string>();
        Page.Request += (_, r) => { if (r.Url.Contains("/api/ingredients?") && r.Url.Contains("scope=pantry") && r.Url.Contains("q=")) requests.Add(r.Url); };
        await OpenAsync("/pantry");

        await Search.PressSequentiallyAsync(mark[..6], new() { Delay = 20 });
        await Search.FillAsync(mark);

        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([mark]);
        Assert.True(requests.Count <= 3, $"The search sent {requests.Count} requests.");
    }

    [Fact]
    public async Task When_the_stock_mark_is_pressed_Then_the_stock_flips_with_a_toast_that_can_be_undone_and_the_row_keeps_its_place()
    {
        var mark = Unique("Позначка");
        var first = await Api.SaveAsync(Pigment("А " + mark) with { InStock = false });
        var second = await Api.SaveAsync(Pigment("Б " + mark) with { InStock = false });
        var third = await Api.SaveAsync(Pigment("В " + mark) with { InStock = false });
        foreach (var i in new[] { first, second, third })
        {
            var recipe = await Api.SaveAsync(Recipe(Unique("Для позначки"), new RecipeItemDto(i.Id, 1)));
            await RecordBatchAsync(recipe.Id);
        }
        await OpenAsync("/pantry");
        await Search.FillAsync(mark);
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name, third.Name]);
        await Expect(Mark(first.Name)).ToHaveAttributeAsync("aria-pressed", "false");

        await Mark(first.Name).ClickAsync();

        await Expect(Toast($"Куплено: {first.Name}")).ToBeVisibleAsync();
        await Expect(Mark(first.Name)).ToHaveAttributeAsync("aria-pressed", "true");
        Assert.True((await SavedIngredientAsync(first)).InStock);
        // «Спершу немає» would send it to the end; it stays where it was until the order changes.
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name, third.Name]);

        await Toast($"Куплено: {first.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await Expect(Mark(first.Name)).ToHaveAttributeAsync("aria-pressed", "false");
        await WaitAsync(async () => !(await SavedIngredientAsync(first)).InStock, "The stock was not given back.");

        await Mark(second.Name).ClickAsync();
        await Expect(Mark(second.Name)).ToHaveAttributeAsync("aria-pressed", "true");
        await Mark(second.Name).ClickAsync();
        await Expect(Toast($"Закінчилось: {second.Name}")).ToBeVisibleAsync();
        await Expect(Mark(second.Name)).ToHaveAttributeAsync("aria-pressed", "false");

        await Sort.ClickAsync(); // changing the order lets rows settle
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name, third.Name]);
    }

    [Fact]
    public async Task When_a_row_is_flipped_in_place_and_the_search_changes_Then_the_order_is_computed_again()
    {
        var mark = Unique("Сталість");
        var first = await Api.SaveAsync(Pigment("А " + mark) with { InStock = false });
        var second = await Api.SaveAsync(Pigment("Б " + mark));
        var recipe = await Api.SaveAsync(Recipe(Unique("Для сталості"), new RecipeItemDto(first.Id, 1)));
        await RecordBatchAsync(recipe.Id);
        await OpenAsync("/pantry");
        await Search.FillAsync(mark);
        await Mark(first.Name).ClickAsync();
        await Expect(Mark(first.Name)).ToHaveAttributeAsync("aria-pressed", "true");

        await Search.FillAsync(mark + " ");
        await Search.FillAsync(mark);

        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name]); // both in stock now: by name
    }

    [Fact]
    public async Task When_an_item_is_pressed_Then_its_form_opens_and_saving_offers_to_bring_back_the_old_values()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Форма відкрита")));
        await OpenAsync("/pantry");
        await Search.FillAsync(pigment.Name);

        await Main(pigment.Name).ClickAsync();

        var form = Dialog($"{pigment.Name} · Барвник");
        await Expect(form).ToBeVisibleAsync();
        await form.GetByLabel("Назва").FillAsync(pigment.Name + " нове");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast($"Збережено: {pigment.Name} нове")).ToBeVisibleAsync();
        await WaitAsync(async () => (await SavedIngredientAsync(pigment)).Name == pigment.Name + " нове", "The name was not saved.");

        await Toast("Збережено:").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await WaitAsync(async () => (await SavedIngredientAsync(pigment)).Name == pigment.Name, "The old name was not brought back.");
    }

    [Fact]
    public async Task When_an_ingredient_is_deleted_from_its_form_Then_a_toast_brings_it_back()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Видалення комори")));
        await OpenAsync("/pantry");
        await Search.FillAsync(pigment.Name);
        await Main(pigment.Name).ClickAsync();

        await Dialog($"{pigment.Name} · Барвник").GetByRole(AriaRole.Button, new() { Name = "Видалити інгредієнт" }).ClickAsync();

        await Expect(Item(pigment.Name)).ToHaveCountAsync(0);
        await Expect(Toast($"Видалено: {pigment.Name}")).ToBeVisibleAsync();

        await Toast($"Видалено: {pigment.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await Expect(Item(pigment.Name)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_new_is_pressed_with_one_category_chosen_Then_the_form_opens_for_it_and_the_ingredient_starts_in_stock()
    {
        await OpenAsync("/pantry/soap");
        await Chip("Барвник").ClickAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();

        var form = Dialog("Новий інгредієнт · Барвник");
        await Expect(form).ToBeVisibleAsync();
        var name = Unique("З комори");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("3");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("100");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast($"Додано: {name}")).ToBeVisibleAsync();
        await Expect(Item(name)).ToBeVisibleAsync();
        await Expect(Mark(name)).ToHaveAttributeAsync("aria-pressed", "true");
    }

    [Fact]
    public async Task When_a_new_ingredient_is_created_out_of_stock_Then_it_is_not_added_to_the_pantry_but_is_found_by_search()
    {
        await OpenAsync("/pantry/soap");
        await Chip("Барвник").ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Барвник");
        var name = Unique("Довідкова");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("3");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("100");
        await form.Locator(".seg-btn", new() { HasText = "Немає" }).ClickAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();

        await Expect(Toast($"Додано: {name}")).ToBeVisibleAsync();
        await Expect(Item(name)).ToHaveCountAsync(0);

        await Search.FillAsync(name);
        await Expect(Page.Locator(".pf-group")).ToHaveTextAsync("З довідника");
        await Expect(Item(name)).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task When_the_search_is_typed_Then_it_takes_no_more_than_the_longest_text_the_server_accepts()
    {
        await OpenAsync("/pantry");

        await Search.FillAsync(new string('а', 150));

        await Expect(Search).ToHaveAttributeAsync("maxlength", "100");
        Assert.Equal(100, (await Search.InputValueAsync()).Length);
    }

    [Fact]
    public async Task When_a_later_request_fails_Then_the_rows_stay_and_a_toast_tells_and_when_the_first_one_fails_the_screen_offers_to_try_again()
    {
        var kept = await Api.SaveAsync(Pigment(Unique("Лишається")));
        await OpenAsync("/pantry");
        await Search.FillAsync(kept.Name);
        await Expect(Item(kept.Name)).ToBeVisibleAsync();
        await Page.RouteAsync(new Regex(@"/api/ingredients\?"), route => route.FulfillAsync(new() { Status = 400, Body = "{}" }));

        await Page.Locator(".sort-btn").ClickAsync();

        await Expect(Toast("Не вдалося завантажити інгредієнти")).ToBeVisibleAsync();
        await Expect(Item(kept.Name)).ToBeVisibleAsync();

        await Page.ReloadAsync();
        await Expect(Page.Locator(".center-state")).ToContainTextAsync("Не вдалося завантажити інгредієнти.");
        await Expect(Page.GetByText("У коморі порожньо.")).ToHaveCountAsync(0);
        await Page.UnrouteAsync(new Regex(@"/api/ingredients\?"));
        await Page.GetByRole(AriaRole.Button, new() { Name = "Спробувати ще" }).ClickAsync();
        await Expect(Page.Locator(".pf-item").First).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_new_is_pressed_with_no_single_category_Then_a_chooser_names_the_lines_of_categories_that_share_a_name()
    {
        await OpenAsync("/pantry");
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" })).ToHaveTextAsync("Новий");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();

        var chooser = Dialog("Новий інгредієнт");
        await Expect(chooser).ToBeVisibleAsync();
        var fragrances = chooser.GetByRole(AriaRole.Button, new() { Name = "Запашка" });
        await Expect(fragrances).ToHaveCountAsync(2);
        await Expect(fragrances.Nth(0)).ToContainTextAsync("Свічки");
        await Expect(fragrances.Nth(1)).ToContainTextAsync("Мило, Парфуми");
        await Expect(chooser.GetByRole(AriaRole.Button, new() { Name = "Ґніт" })).ToHaveCountAsync(1);
        await Expect(chooser.GetByRole(AriaRole.Button, new() { Name = "Ґніт" })).Not.ToContainTextAsync("Свічки");

        await fragrances.Nth(0).ClickAsync();

        await Expect(Dialog("Новий інгредієнт · Запашка")).ToBeVisibleAsync();
        await Expect(Dialog("Новий інгредієнт · Запашка").GetByLabel("Порція на 1 шт")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_name_is_searched_Then_the_search_clears_with_escape_and_a_second_escape_goes_back()
    {
        await OpenAsync("/perfume");
        await Page.Locator(".list-foot").GetByRole(AriaRole.Link, new() { Name = "Комора" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/pantry$"));
        await Search.FillAsync("щось");

        await Page.Keyboard.PressAsync("Escape");
        await Expect(Search).ToHaveValueAsync("");
        await Expect(Page).ToHaveURLAsync(new Regex("/pantry$"));

        await Page.Keyboard.PressAsync("Escape"); // the first press only left the field
        if (new Regex("/pantry$").IsMatch(Page.Url)) await Page.Keyboard.PressAsync("Escape");

        await Expect(Page).ToHaveURLAsync(new Regex("/perfume$"));
    }

    [Fact]
    public async Task When_a_form_is_open_over_the_pantry_Then_escape_closes_only_the_form()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Над коморою")));
        await OpenAsync("/pantry");
        await Search.FillAsync(pigment.Name);
        await Main(pigment.Name).ClickAsync();
        await Expect(Dialog($"{pigment.Name} · Барвник")).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");

        await Expect(Dialog($"{pigment.Name} · Барвник")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex("/pantry$"));
    }

    [Fact]
    public async Task When_the_recipe_list_has_missing_ingredients_Then_the_pantry_button_carries_their_number_and_opens_the_pantry()
    {
        var box = await Api.SaveAsync(Pigment(Unique("Для значка")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Зі значком"), new RecipeItemDto(box.Id, 1)));
        await RecordBatchAsync(recipe.Id);
        await OpenAsync("/soap");

        var button = Page.Locator(".list-foot").GetByRole(AriaRole.Link, new() { NameRegex = new Regex(@"^Комора: \d+$") });
        await Expect(button).ToBeVisibleAsync();
        await Expect(button.Locator(".count")).ToHaveTextAsync(new Regex(@"^\d+$"));

        await button.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/pantry$"));
        await Expect(Item(box.Name)).ToBeVisibleAsync();
    }

    [Theory]
    [InlineData(390, false)]
    [InlineData(720, true)]
    [InlineData(800, true)]
    public async Task When_the_screen_is_a_phone_or_a_tablet_Then_the_list_is_rows_or_tiles(int width, bool tiles)
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Розкладка")) with { InStock = false });
        await Api.SaveAsync(Recipe(Unique("Для розкладки"), new RecipeItemDto(pigment.Id, 1)));
        await Page.SetViewportSizeAsync(width, 900);
        await OpenAsync("/pantry");
        var item = Item(pigment.Name);
        await Expect(item).ToBeVisibleAsync();

        var box = (await item.BoundingBoxAsync())!;
        var thumb = (await item.Locator(".thumb").BoundingBoxAsync())!;
        var mark = (await item.GetByRole(AriaRole.Button, new() { Name = "В наявності" }).BoundingBoxAsync())!;

        Assert.True(mark.Width >= 48 && mark.Height >= 48, $"The stock mark is {mark.Width}×{mark.Height} at {width}px.");
        if (tiles)
        {
            Assert.True(Math.Abs(thumb.Width / thumb.Height - 4.0 / 3) < 0.05, $"The photo is {thumb.Width}×{thumb.Height}, not 4:3.");
            Assert.True(thumb.Width >= box.Width - 1, "The photo does not span the tile.");
            Assert.True(mark.X >= box.X + box.Width / 2 && mark.Y <= box.Y + thumb.Height, "The mark is not in the photo's corner.");
        }
        else
        {
            Assert.Equal(48, Math.Round(thumb.Width));
            Assert.True(mark.X + mark.Width <= box.X + box.Width + 1 && mark.X > box.X + box.Width / 2, "The mark is not at the right end of the row.");
            Assert.True(box.Height < 100, $"The row is {box.Height}px high.");
        }
        // The stretched button covers the whole item.
        var hit = await item.Locator(".pf-main").EvaluateAsync<double[]>(
            "e => { const r = getComputedStyle(e, '::after'); const p = e.closest('.pf-item').getBoundingClientRect(); return [parseFloat(r.width), parseFloat(r.height), p.width, p.height]; }");
        Assert.True(Math.Abs(hit[0] - hit[2]) < 2 && Math.Abs(hit[1] - hit[3]) < 2, $"The item's button covers {hit[0]}×{hit[1]} of {hit[2]}×{hit[3]}.");
    }

    [Theory]
    [InlineData(800, 4)]
    [InlineData(1280, 5)]
    public async Task When_the_screen_is_a_tablet_Then_the_tiles_form_four_columns_at_800px_and_five_at_1280px(int width, int columns)
    {
        await Page.SetViewportSizeAsync(width, 900);
        await OpenAsync("/pantry");

        var count = await Page.Locator(".pf-list").EvaluateAsync<int>("e => getComputedStyle(e).gridTemplateColumns.split(' ').length");

        Assert.Equal(columns, count);
    }

    [Theory]
    [InlineData(320)]
    [InlineData(360)]
    [InlineData(390)]
    [InlineData(720)]
    [InlineData(800)]
    public async Task When_the_screen_is_320_to_800px_wide_Then_the_header_fits_the_title_the_new_button_and_all_four_switch_buttons(int width)
    {
        await Page.SetViewportSizeAsync(width, 780);
        await OpenAsync("/pantry");

        var head = Page.Locator(".list-head");
        var heading = head.GetByRole(AriaRole.Heading, new() { Name = "Комора" });
        await Expect(heading).ToBeVisibleAsync();
        var title = await heading.EvaluateAsync<int[]>("e => [e.scrollWidth, e.clientWidth]");
        Assert.True(title[0] <= title[1], $"The heading is truncated at {width}px: {title[0]} > {title[1]}.");
        var size = await head.EvaluateAsync<int[]>("e => [e.scrollWidth, e.clientWidth]");
        Assert.True(size[0] <= size[1], $"The header overflows at {width}px: {size[0]} > {size[1]}.");
        foreach (var line in new[] { "Усі", "Свічки", "Мило", "Парфуми" })
        {
            var button = head.GetByRole(AriaRole.Button, new() { Name = line });
            await Expect(button).ToBeVisibleAsync();
            var box = (await button.BoundingBoxAsync())!;
            Assert.True(box.Height >= 48, $"«{line}» is {box.Height}px high at {width}px, lower than 48.");
            var label = await button.Locator(".seg-label").EvaluateAsync<int[]>("e => [e.scrollWidth, e.clientWidth]");
            Assert.True(label[0] <= label[1], $"«{line}» is truncated at {width}px.");
        }
        var plus = (await head.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).BoundingBoxAsync())!;
        Assert.True(plus.Width >= 44 && plus.Height >= 44, $"«+ Новий» is {plus.Width}×{plus.Height} at {width}px.");
        var page = await Page.EvaluateAsync<int[]>("() => [document.documentElement.scrollWidth, document.documentElement.clientWidth]");
        Assert.True(page[0] <= page[1], $"The page scrolls sideways at {width}px.");
    }

    [Fact]
    public async Task When_the_chips_do_not_fit_on_a_phone_Then_they_scroll_sideways_in_one_row_and_on_a_tablet_they_wrap()
    {
        await OpenAsync("/pantry");
        var phone = await Page.Locator(".pf-chips").EvaluateAsync<double[]>("e => [e.scrollWidth, e.clientWidth, e.getBoundingClientRect().height]");
        Assert.True(phone[0] > phone[1], "The chips fit in one row; the test needs more of them.");
        Assert.True(phone[2] < 60, $"The chips take {phone[2]}px: they wrap on a phone.");

        await Page.SetViewportSizeAsync(800, 900);

        var tablet = await Page.Locator(".pf-chips").EvaluateAsync<double[]>("e => [e.scrollWidth, e.clientWidth, e.getBoundingClientRect().height]");
        Assert.True(tablet[0] <= tablet[1] + 1, "The chips scroll on a tablet.");
        Assert.True(tablet[2] > 60, "The chips do not wrap on a tablet.");
    }

    [Fact]
    public async Task When_a_chip_is_chosen_Then_a_check_replaces_its_icon_and_the_quiet_ones_have_no_edge()
    {
        await OpenAsync("/pantry/soap");
        var chip = Chip("Барвник");
        Assert.Equal("none", await chip.EvaluateAsync<string>("e => getComputedStyle(e).boxShadow"));
        await Expect(chip.Locator("i")).Not.ToHaveClassAsync(new Regex("ph-check"));

        await chip.ClickAsync();

        await Expect(chip.Locator("i")).ToHaveClassAsync(new Regex("ph-check"));
        Assert.NotEqual("none", await chip.EvaluateAsync<string>("e => getComputedStyle(e).boxShadow"));
    }

    [Fact]
    public async Task When_all_lines_are_shown_Then_the_screen_is_lavender_and_a_line_gives_it_the_line_hue()
    {
        await OpenAsync("/pantry");
        var root = await ColorAsync("body", "--color-accent");

        await Expect(Page.Locator(".screen")).Not.ToHaveClassAsync(new Regex("line-tone"));
        Assert.Equal(root, await ColorAsync(".screen", "--color-accent"));

        await Page.Locator(".lines").GetByRole(AriaRole.Button, new() { Name = "Парфуми" }).ClickAsync();

        await Expect(Page.Locator(".screen")).ToHaveClassAsync(new Regex("line-tone"));
        Assert.NotEqual(root, await ColorAsync(".screen", "--color-accent"));
        Assert.Equal(Categories.Line(CosmeticLine.Perfume).Hue.ToString(),
            await Page.Locator(".screen").EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('--line-hue').trim()"));
    }

    [Fact]
    public async Task When_all_lines_are_shown_Then_an_item_of_a_one_line_category_takes_its_line_and_a_shared_one_stays_lavender()
    {
        var wax = await Api.SaveAsync(Wax(Unique("Віск тону")));
        var oil = await Api.SaveAsync(Fragrance(Unique("Запашка тону")));
        await OpenAsync("/pantry");

        await Expect(Item(wax.Name)).ToHaveClassAsync(new Regex("line-tone"));
        await Expect(Item(wax.Name)).ToHaveAttributeAsync("style", new Regex($"--line-hue:{Categories.Line(CosmeticLine.Candle).Hue}"));
        await Expect(Item(oil.Name)).Not.ToHaveClassAsync(new Regex("line-tone"));

        await Main(wax.Name).ClickAsync();
        var form = Dialog($"{wax.Name} · Віск");
        await Expect(form).ToHaveClassAsync(new Regex("line-tone"));
        await Page.Keyboard.PressAsync("Escape");
        await Main(oil.Name).ClickAsync();
        await Expect(Dialog($"{oil.Name} · Запашка")).Not.ToHaveClassAsync(new Regex("line-tone"));
    }

    [Fact]
    public async Task When_an_ingredient_is_out_of_stock_Then_its_mark_is_a_ring_and_when_it_is_at_home_a_check()
    {
        var owned = await Api.SaveAsync(Pigment(Unique("Є вдома")));
        var gone = await Api.SaveAsync(Pigment(Unique("Немає вдома")) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Рецепт"), new RecipeItemDto(gone.Id, 1)));
        await OpenAsync("/pantry");

        await Expect(Mark(owned.Name)).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Mark(owned.Name).Locator("i")).ToHaveClassAsync(new Regex("ph-check"));
        await Expect(Mark(gone.Name)).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Item(gone.Name).Locator(".pf-need-row")).ToContainTextAsync("Немає");
        await Expect(Item(owned.Name).Locator(".pf-need-row")).ToHaveCountAsync(0);
        _ = recipe;
    }
}
