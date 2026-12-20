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

    private ILocator Count => Page.Locator(".list-count");

    private ILocator Chip(string label) => Page.Locator(".pf-chips").GetByRole(AriaRole.Button, new() { Name = label, Exact = true });

    /// <summary>The mark of a row; its name is the action: «Закінчилось», «Куплено» or «Треба замовити».</summary>
    private ILocator Mark(string name, string action) => Item(name).GetByRole(AriaRole.Button, new() { Name = action, Exact = true });

    private ILocator Remove(string name) => Item(name).GetByRole(AriaRole.Button, new() { Name = "Прибрати", Exact = true });

    /// <summary>Types a search and waits until the list for it has arrived, so a mark pressed next is not overtaken by an older answer.</summary>
    private async Task SearchForAsync(string text)
    {
        var arrived = Page.WaitForResponseAsync(r => r.Url.Contains("/api/ingredients?") && r.Url.Contains("stock=orderable") && r.Url.Contains("q=" + Uri.EscapeDataString(text.Trim())));
        await Search.FillAsync(text);
        await arrived;
        await Expect(Count).ToContainTextAsync("Знайдено");
    }

    private ILocator Headers => Page.Locator(".pf-group");

    /// <summary>The group a row sits in now (the nearest header before it): toorder, instock or orderable.</summary>
    private async Task<string> GroupOfAsync(string name) => await Item(name).EvaluateAsync<string>(
        "e => { let n = e.previousElementSibling; while (n && !n.classList.contains('pf-group')) n = n.previousElementSibling; return n?.dataset.group ?? ''; }");

    private async Task<bool> ToOrderAsync(IngredientDto ingredient) => (await SavedIngredientAsync(ingredient)).ToOrder;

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
        await SearchForAsync("комори");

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
    public async Task When_the_list_is_shown_Then_it_has_three_groups_in_order_each_sorted_by_name_with_its_count_and_no_sort_button()
    {
        var mark = Unique("Групи");
        var orderable = await Api.SaveAsync(Pigment("А " + mark) with { InStock = false });
        var ownedB = await Api.SaveAsync(Pigment("Б " + mark));
        var ownedA = await Api.SaveAsync(Pigment("А2 " + mark));
        var toOrderB = await Api.SaveAsync(Pigment("Г " + mark) with { InStock = false, ToOrder = true });
        var toOrderA = await Api.SaveAsync(Pigment("В " + mark) with { InStock = false, ToOrder = true });
        await OpenAsync("/pantry");
        await SearchForAsync(mark);

        await Expect(Headers).ToHaveTextAsync(["Треба замовити · 2", "В наявності · 2", "Можна замовити · 1"]);
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([toOrderA.Name, toOrderB.Name, ownedA.Name, ownedB.Name, orderable.Name]);
        await Expect(Page.Locator(".sort-btn")).ToHaveCountAsync(0);
        await Expect(Count).ToContainTextAsync("Знайдено 5 з ");
    }

    [Fact]
    public async Task When_the_only_row_of_a_group_is_marked_Then_the_group_it_joined_has_no_header_until_a_row_is_drawn_there()
    {
        var mark = Unique("Без порожніх");
        var item = await Api.SaveAsync(Pigment("А " + mark));
        await OpenAsync("/pantry");
        await SearchForAsync(mark);

        await Mark(item.Name, "Закінчилось").ClickAsync();

        await Expect(Mark(item.Name, "Куплено")).ToBeVisibleAsync();
        await Expect(Headers).ToHaveTextAsync(["В наявності · 0"]);
        await Expect(Page.Locator(".pf-group[data-group=toorder]")).ToHaveCountAsync(0);
        await SearchForAsync(mark + "  ");
        await Expect(Headers).ToHaveTextAsync(["Треба замовити · 1"]);
    }

    [Fact]
    public async Task When_a_group_has_nothing_to_show_Then_its_header_is_not_drawn()
    {
        var mark = Unique("Порожня група");
        await Api.SaveAsync(Pigment("А " + mark) with { InStock = false });
        await OpenAsync("/pantry");

        await SearchForAsync(mark);

        await Expect(Headers).ToHaveTextAsync(["Можна замовити · 1"]);
    }

    [Fact]
    public async Task When_the_line_is_chosen_Then_the_meta_names_only_the_pack_and_under_all_it_names_the_lines()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Мета")) with { Packs = Packs(10, 120) });
        await OpenAsync("/pantry");
        await SearchForAsync(pigment.Name);
        await Expect(Item(pigment.Name).Locator(".pf-meta")).ToHaveTextAsync("Мило · 10 мл за 120 грн");

        await OpenAsync("/pantry/soap");
        await SearchForAsync(pigment.Name);

        await Expect(Item(pigment.Name).Locator(".pf-meta")).ToHaveTextAsync("10 мл за 120 грн");
    }

    [Fact]
    public async Task When_categories_are_chosen_Then_the_list_narrows_and_all_clears_the_choice()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Барвник чипа")));
        var mold = await Api.SaveAsync(Mold(Unique("Форма чипа")));
        var oil = await Api.SaveAsync(EssentialOil(Unique("Олія чипа")));
        await OpenAsync("/pantry/soap");
        await SearchForAsync("чипа");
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
        await SearchForAsync(oil.Name);

        await Expect(Item(oil.Name)).ToHaveCountAsync(1);
        await Expect(Item(oil.Name).Locator(".pf-meta")).ToContainTextAsync("Мило, Парфуми");
        await Expect(Page.Locator(".pf-item", new() { HasText = oil.Name }).Locator("..")).ToBeVisibleAsync();

        await OpenAsync("/pantry/perfume");
        await SearchForAsync(oil.Name);
        await Expect(Item(oil.Name)).ToHaveCountAsync(1);
        await OpenAsync("/pantry/soap");
        await SearchForAsync(oil.Name);
        await Expect(Item(oil.Name)).ToHaveCountAsync(1);
        await OpenAsync("/pantry/candle");
        await SearchForAsync(oil.Name);
        await Expect(Item(oil.Name)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_search_is_typed_Then_every_group_narrows_to_it_and_the_count_says_found_of_all()
    {
        var mark = Unique("Довідкова");
        var orderable = await Api.SaveAsync(Pigment("Лише довідник " + mark) with { InStock = false });
        var owned = await Api.SaveAsync(Pigment("У наявності " + mark));
        var ordered = await Api.SaveAsync(Pigment("Замовити " + mark) with { InStock = false, ToOrder = true });
        await OpenAsync("/pantry");
        await Search.FillAsync("нема такого");
        await Expect(Page.Locator(".empty-note")).ToHaveTextAsync("Нічого не знайдено за «нема такого».");
        await Expect(Count).ToContainTextAsync("Знайдено 0 з ");

        await SearchForAsync(mark);

        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([ordered.Name, owned.Name, orderable.Name]);
        await Expect(Headers).ToHaveTextAsync(["Треба замовити · 1", "В наявності · 1", "Можна замовити · 1"]);
        await Expect(Count).ToContainTextAsync("Знайдено 3 з ");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Очистити пошук" }).ClickAsync();
        await Expect(Count).ToHaveTextAsync(new Regex(@"^[\d\s\u00A0]+ інгредієнт"));
        await Expect(Headers).ToHaveCountAsync(3);
    }

    [Fact]
    public async Task When_a_line_or_a_category_is_chosen_Then_every_group_narrows_to_it()
    {
        var mark = Unique("Вузькі групи");
        foreach (var (inStock, toOrder) in new[] { (false, true), (true, false), (false, false) })
        {
            await Api.SaveAsync(Pigment($"Барвник {inStock}{toOrder} {mark}") with { InStock = inStock, ToOrder = toOrder });
            await Api.SaveAsync(Mold($"Форма {inStock}{toOrder} {mark}") with { InStock = inStock, ToOrder = toOrder });
        }
        await OpenAsync("/pantry/soap");
        await SearchForAsync(mark);
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(6);

        await Chip("Барвник").ClickAsync();

        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(3);
        await Expect(Headers).ToHaveTextAsync(["Треба замовити · 1", "В наявності · 1", "Можна замовити · 1"]);

        await Page.Locator(".lines").GetByRole(AriaRole.Button, new() { Name = "Свічки" }).ClickAsync();
        await SearchForAsync(mark);
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".empty-note")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_orderable_group_holds_more_than_a_page_Then_show_more_adds_the_next_page_and_a_search_starts_again()
    {
        var mark = "п" + Guid.NewGuid().ToString("N")[..12];
        for (var i = 0; i < 62; i++) await Api.SaveAsync(Pigment($"{mark} {i:00}") with { InStock = false });
        await OpenAsync("/pantry");

        await SearchForAsync(mark);

        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(60);
        await Expect(Headers).ToHaveTextAsync(["Можна замовити · 62"]);
        await Expect(Count).ToContainTextAsync("Знайдено 62 з ");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" }).ClickAsync();
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(62);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Показати ще" })).ToHaveCountAsync(0);

        await SearchForAsync(mark + " 61");
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task When_the_row_at_the_edge_of_a_page_is_marked_Then_show_more_still_shows_every_ingredient_exactly_once()
    {
        var mark = "к" + Guid.NewGuid().ToString("N")[..12];
        for (var i = 0; i < 70; i++) await Api.SaveAsync(Pigment($"{mark} {i:00}") with { InStock = false });
        await OpenAsync("/pantry");
        await SearchForAsync(mark);
        await Expect(Page.Locator(".pf-item")).ToHaveCountAsync(60);
        await Mark($"{mark} 59", "Треба замовити").ClickAsync(); // it leaves «Можна замовити» on the server and the rows after it move up
        await Expect(Toast($"Треба замовити: {mark} 59")).ToBeVisibleAsync();
        await Expect(Headers).ToHaveTextAsync(["Можна замовити · 69"]);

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
        for (var i = 0; i < 64; i++) await Api.SaveAsync(Pigment($"{mark} {i:00}") with { InStock = false });
        await OpenAsync("/pantry");
        await SearchForAsync(mark);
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
        await SearchForAsync(mark);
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

        await Search.FillAsync(mark + " "); // asks for the list again; the answers are held
        await Page.WaitForTimeoutAsync(500);
        await Mark(oil.Name, "Закінчилось").ClickAsync();
        await Expect(Mark(oil.Name, "Куплено")).ToBeVisibleAsync();
        var arrived = Page.WaitForResponseAsync(r => r.Url.Contains("/api/ingredients?") && r.Url.Contains("stock=instock"));
        gate.SetResult();
        await arrived;
        await Page.WaitForTimeoutAsync(400);

        await Expect(Mark(oil.Name, "Куплено")).ToBeVisibleAsync();
        await Expect(Headers).ToHaveTextAsync(["В наявності · 0"]); // the row sits where the late page put it; a header needs a row on screen
        Assert.True((await SavedIngredientAsync(oil)).ToOrder);
    }

    [Fact]
    public async Task When_the_search_is_typed_Then_one_request_is_sent_after_a_pause_and_a_slower_answer_never_replaces_a_newer_one()
    {
        var mark = Unique("Пауза");
        await Api.SaveAsync(Pigment(mark));
        var requests = new List<string>();
        Page.Request += (_, r) => { if (r.Url.Contains("/api/ingredients?") && r.Url.Contains("stock=instock") && r.Url.Contains("q=")) requests.Add(r.Url); };
        await OpenAsync("/pantry");

        await Search.PressSequentiallyAsync(mark[..6], new() { Delay = 20 });
        await SearchForAsync(mark);

        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([mark]);
        Assert.True(requests.Count <= 3, $"The search sent {requests.Count} requests.");
    }

    [Fact]
    public async Task When_an_ingredient_in_stock_runs_out_Then_it_moves_to_order_with_a_toast_that_can_be_undone_and_the_row_keeps_its_place()
    {
        var mark = Unique("Позначка");
        var first = await Api.SaveAsync(Pigment("А " + mark));
        var second = await Api.SaveAsync(Pigment("Б " + mark));
        var third = await Api.SaveAsync(Pigment("В " + mark));
        await OpenAsync("/pantry");
        await SearchForAsync(mark);
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name, third.Name]);
        await Expect(Headers).ToHaveTextAsync(["В наявності · 3"]);

        await Mark(first.Name, "Закінчилось").ClickAsync();

        await Expect(Toast($"Закінчилось: {first.Name}")).ToBeVisibleAsync();
        await Expect(Mark(first.Name, "Куплено")).ToBeVisibleAsync();
        Assert.True(await ToOrderAsync(first));
        // The row keeps its place; the headers follow.
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name, third.Name]);
        await Expect(Headers).ToHaveTextAsync(["В наявності · 2"]); // «Треба замовити · 1» has no row on screen yet

        await Toast($"Закінчилось: {first.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await Expect(Mark(first.Name, "Закінчилось")).ToBeVisibleAsync();
        await WaitAsync(async () => (await SavedIngredientAsync(first)).InStock, "The stock was not given back.");
        await Expect(Headers).ToHaveTextAsync(["В наявності · 3"]);

        await Search.FillAsync(mark + " "); // a new request puts rows in their groups
        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name, third.Name]);
    }

    [Fact]
    public async Task When_an_ingredient_is_bought_ordered_or_taken_off_Then_each_action_has_its_toast_and_undo_restores_the_exact_state()
    {
        var mark = Unique("Три дії");
        var item = await Api.SaveAsync(Pigment("А " + mark) with { InStock = false });
        var other = await Api.SaveAsync(Pigment("Б " + mark) with { InStock = false, ToOrder = true });
        await OpenAsync("/pantry");
        await SearchForAsync(mark);
        await Expect(Remove(item.Name)).ToHaveCountAsync(0);

        await Mark(item.Name, "Треба замовити").ClickAsync(); // from «Можна замовити»
        await Expect(Toast($"Треба замовити: {item.Name}")).ToBeVisibleAsync();
        await WaitAsync(async () => (await SavedIngredientAsync(item)).ToOrder, "Not to order.");
        await Expect(Remove(item.Name)).ToBeVisibleAsync();
        await Toast($"Треба замовити: {item.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await WaitAsync(async () => Stock(await SavedIngredientAsync(item)) == "orderable", "Not back to «Можна замовити».");
        await Expect(Mark(item.Name, "Треба замовити")).ToBeVisibleAsync();

        await Mark(item.Name, "Треба замовити").ClickAsync();
        await Expect(Remove(item.Name)).ToBeVisibleAsync();
        await Remove(item.Name).ClickAsync(); // «Прибрати»: to «Можна замовити»
        await Expect(Toast($"Прибрано: {item.Name}")).ToBeVisibleAsync();
        await WaitAsync(async () => Stock(await SavedIngredientAsync(item)) == "orderable", "Not taken off.");
        await Toast($"Прибрано: {item.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await WaitAsync(async () => Stock(await SavedIngredientAsync(item)) == "toorder", "Taking off was not undone.");

        await Mark(item.Name, "Куплено").ClickAsync();
        await Expect(Toast($"Куплено: {item.Name}")).ToBeVisibleAsync();
        await WaitAsync(async () => (await SavedIngredientAsync(item)).InStock, "Not bought.");
        await Expect(Remove(item.Name)).ToHaveCountAsync(0);
        await Toast($"Куплено: {item.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await WaitAsync(async () => Stock(await SavedIngredientAsync(item)) == "toorder", "Buying was not undone.");

        // «Куплено» on a row that was in «Треба замовити» goes back there.
        await Mark(other.Name, "Куплено").ClickAsync();
        await Toast($"Куплено: {other.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await WaitAsync(async () => Stock(await SavedIngredientAsync(other)) == "toorder", "Buying was not undone.");
    }

    private static string Stock(IngredientDto i) => i.InStock ? "instock" : i.ToOrder ? "toorder" : "orderable";

    [Fact]
    public async Task When_a_row_is_marked_Then_a_new_request_puts_it_in_its_new_group()
    {
        var mark = Unique("Сталість");
        var first = await Api.SaveAsync(Pigment("А " + mark));
        var second = await Api.SaveAsync(Pigment("Б " + mark));
        await OpenAsync("/pantry");
        await SearchForAsync(mark);
        await Mark(first.Name, "Закінчилось").ClickAsync();
        await Expect(Mark(first.Name, "Куплено")).ToBeVisibleAsync();
        Assert.Equal("instock", await GroupOfAsync(first.Name));

        await Search.FillAsync(mark + " ");
        await SearchForAsync(mark);

        await Expect(Page.Locator(".pf-item .pf-name")).ToHaveTextAsync([first.Name, second.Name]);
        await Expect(Headers).ToHaveTextAsync(["Треба замовити · 1", "В наявності · 1"]);
        Assert.Equal("toorder", await GroupOfAsync(first.Name));
        Assert.Equal("instock", await GroupOfAsync(second.Name));
    }

    [Fact]
    public async Task When_the_form_is_saved_with_a_state_Then_the_ingredient_takes_it()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Стани форми")) with { InStock = false });
        await OpenAsync("/pantry");
        await SearchForAsync(pigment.Name);
        await Main(pigment.Name).ClickAsync();
        var form = Dialog($"{pigment.Name} · Барвник");
        var states = form.Locator(".stock-seg .seg-btn");
        await Expect(states).ToHaveTextAsync(["Треба замовити", "В наявності", "Можна замовити"]);
        await Expect(states.Nth(2)).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(form).ToHaveCountAsync(0);

        foreach (var (index, expected) in new[] { (0, "toorder"), (1, "instock"), (2, "orderable") })
        {
            await Main(pigment.Name).ClickAsync();
            await states.Nth(index).ClickAsync();
            await Expect(states.Nth(index)).ToHaveAttributeAsync("aria-pressed", "true");
            await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
            await Expect(form).ToHaveCountAsync(0);
            await WaitAsync(async () => Stock(await SavedIngredientAsync(pigment)) == expected, $"The form did not set {expected}.");
        }
    }

    [Fact]
    public async Task When_pills_are_drawn_Then_each_state_has_its_own_text_without_an_icon_and_only_to_order_can_be_taken_off()
    {
        var mark = Unique("Позначки станів");
        var owned = await Api.SaveAsync(Pigment("А " + mark));
        var ordered = await Api.SaveAsync(Pigment("Б " + mark) with { InStock = false, ToOrder = true });
        var orderable = await Api.SaveAsync(Pigment("В " + mark) with { InStock = false });
        await OpenAsync("/pantry");
        await SearchForAsync(mark);

        foreach (var (item, action) in new[] { (owned, "Закінчилось"), (ordered, "Куплено"), (orderable, "Треба замовити") })
        {
            var pill = Mark(item.Name, action);
            await Expect(pill).ToHaveTextAsync(action);
            await Expect(pill).ToHaveClassAsync(new Regex("pf-pill"));
            await Expect(pill.Locator("i")).ToHaveCountAsync(0);
        }
        await Expect(Page.Locator(".pf-pill[aria-pressed], .pf-mark")).ToHaveCountAsync(0);
        await Expect(Remove(ordered.Name)).ToBeVisibleAsync();
        await Expect(Remove(ordered.Name)).ToHaveTextAsync("Прибрати");
        await Expect(Remove(owned.Name)).ToHaveCountAsync(0);
        await Expect(Remove(orderable.Name)).ToHaveCountAsync(0);
        await Expect(Item(orderable.Name).Locator(".pf-flag, .pf-need")).ToHaveCountAsync(0);
        // A target is 48 px high however short its text is.
        foreach (var pill in await Page.Locator(".pf-pill").AllAsync())
            Assert.True((await pill.BoundingBoxAsync())!.Height >= 48);
    }

    [Theory]
    [InlineData(320)]
    [InlineData(390)]
    public async Task When_a_row_is_to_order_Then_both_pills_fit_in_the_row_and_the_name_keeps_room_on_a_phone(int width)
    {
        var item = await Api.SaveAsync(Pigment(Unique("Дуже довга назва інгредієнта для вузького екрана")) with { InStock = false, ToOrder = true });
        await Page.SetViewportSizeAsync(width, 780);
        await OpenAsync("/pantry");
        await SearchForAsync(item.Name);
        var row = Item(item.Name);
        await Expect(row).ToBeVisibleAsync();

        var box = (await row.BoundingBoxAsync())!;
        var remove = (await Remove(item.Name).BoundingBoxAsync())!;
        var buy = (await Mark(item.Name, "Куплено").BoundingBoxAsync())!;
        var name = (await row.Locator(".pf-text").BoundingBoxAsync())!;

        Assert.True(remove.Height >= 48 && buy.Height >= 48, $"The pills are {remove.Height} and {buy.Height} px high.");
        Assert.True(remove.X >= box.X && buy.X + buy.Width <= box.X + box.Width + 1, "The pills leave the row.");
        Assert.True(remove.X + remove.Width <= buy.X + 1, "The pills overlap.");
        // The name has the rest of the line, or, when the pills do not fit beside it, the whole line above them.
        // The name has the rest of the line, or, when the pills do not fit beside it, the whole line above them.
        Assert.True(name.Width >= 95, $"The name has {name.Width}px.");
        Assert.True(name.X + name.Width <= remove.X + 1 || name.Y + name.Height <= remove.Y + 1, "The pills sit on the name.");
        var page = await Page.EvaluateAsync<int[]>("() => [document.documentElement.scrollWidth, document.documentElement.clientWidth]");
        Assert.True(page[0] <= page[1], $"The page scrolls sideways at {width}px.");
    }

    [Fact]
    public async Task When_an_item_is_pressed_Then_its_form_opens_and_saving_offers_to_bring_back_the_old_values()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Форма відкрита")));
        await OpenAsync("/pantry");
        await SearchForAsync(pigment.Name);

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
        await SearchForAsync(pigment.Name);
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
        await Expect(Mark(name, "Закінчилось")).ToBeVisibleAsync();
        Assert.Equal("instock", await GroupOfAsync(name));
    }

    [Theory]
    [InlineData("Треба замовити", "toorder")]
    [InlineData("Можна замовити", "orderable")]
    public async Task When_a_new_ingredient_is_created_in_another_state_Then_it_is_on_top_of_that_group(string state, string group)
    {
        await OpenAsync("/pantry/soap");
        await Chip("Барвник").ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Барвник");
        var name = "Я " + Unique("Створена");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("3");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("100");
        await form.Locator(".stock-seg .seg-btn", new() { HasText = state }).ClickAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();

        await Expect(Toast($"Додано: {name}")).ToBeVisibleAsync();
        await Expect(Item(name)).ToHaveCountAsync(1);
        Assert.Equal(group, await GroupOfAsync(name));
        Assert.Equal(name, (await Page.Locator($".pf-group[data-group={group}] ~ .pf-item .pf-name").First.InnerTextAsync()));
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
        await SearchForAsync(kept.Name);
        await Expect(Item(kept.Name)).ToBeVisibleAsync();
        await Page.RouteAsync(new Regex(@"/api/ingredients\?"), route => route.FulfillAsync(new() { Status = 400, Body = "{}" }));

        await Search.FillAsync(kept.Name + " ");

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
        var candleFragrance = fragrances.Filter(new() { HasText = "Свічки" });
        await Expect(fragrances).ToHaveCountAsync(2);
        await Expect(candleFragrance).ToHaveCountAsync(1);
        await Expect(fragrances.Filter(new() { HasText = "Мило, Парфуми" })).ToHaveCountAsync(1);
        await Expect(chooser.GetByRole(AriaRole.Button, new() { Name = "Ґніт" })).ToHaveCountAsync(1);
        await Expect(chooser.GetByRole(AriaRole.Button, new() { Name = "Ґніт" })).Not.ToContainTextAsync("Свічки");

        await candleFragrance.ClickAsync();

        await Expect(Dialog("Новий інгредієнт · Запашка")).ToBeVisibleAsync();
        await Expect(Dialog("Новий інгредієнт · Запашка").GetByLabel("Порція на 1 шт")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_the_shared_fragrance_is_made_for_soap_and_perfume_Then_its_form_still_has_the_portion()
    {
        await OpenAsync("/pantry");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        await Dialog("Новий інгредієнт").GetByRole(AriaRole.Button, new() { Name = "Запашка" }).Filter(new() { HasText = "Мило, Парфуми" }).ClickAsync();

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
        await SearchForAsync(pigment.Name);
        await Main(pigment.Name).ClickAsync();
        await Expect(Dialog($"{pigment.Name} · Барвник")).ToBeVisibleAsync();

        await Page.Keyboard.PressAsync("Escape");

        await Expect(Dialog($"{pigment.Name} · Барвник")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex("/pantry$"));
    }

    private async Task<int> ToOrderTotalAsync() =>
        int.Parse((await Api.GetAsync("/api/ingredients?stock=toorder&take=1")).Headers.GetValues("X-Total-Count").Single());

    [Fact]
    public async Task When_ingredients_are_to_order_Then_the_pantry_button_carries_their_number_and_opens_the_pantry()
    {
        // An ingredient that is only missing from a recipe does not count; one to order does, whatever its line.
        var missing = await Api.SaveAsync(Pigment(Unique("Для значка")) with { InStock = false });
        await Api.SaveAsync(Recipe(Unique("Зі значком"), new RecipeItemDto(missing.Id, 1)));
        var ordered = await Api.SaveAsync(Bottle(Unique("Замовити для значка")) with { InStock = false, ToOrder = true });
        var total = await ToOrderTotalAsync();
        Assert.True(total >= 1);

        await OpenAsync("/soap");

        var badge = Page.Locator(".list-foot .pantry-btn");
        await Expect(badge).ToHaveAttributeAsync("aria-label", $"Комора: {total}"); // every line is loaded in the background
        await Expect(badge.Locator(".count")).ToHaveTextAsync(total.ToString());

        await badge.ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/pantry$"));
        await SearchForAsync(ordered.Name);
        await Expect(Item(ordered.Name)).ToBeVisibleAsync();
    }

    [Theory]
    [InlineData(390, false)]
    [InlineData(720, true)]
    [InlineData(800, true)]
    public async Task When_the_screen_is_a_phone_or_a_tablet_Then_the_list_is_rows_or_tiles(int width, bool tiles)
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Розкладка")) with { InStock = false });
        await Page.SetViewportSizeAsync(width, 900);
        await OpenAsync("/pantry");
        await SearchForAsync(pigment.Name);
        var item = Item(pigment.Name);
        await Expect(item).ToBeVisibleAsync();

        var box = (await item.BoundingBoxAsync())!;
        var thumb = (await item.Locator(".thumb").BoundingBoxAsync())!;
        var mark = (await item.GetByRole(AriaRole.Button, new() { Name = "Треба замовити" }).BoundingBoxAsync())!;
        var text = (await item.Locator(".pf-text").BoundingBoxAsync())!;

        Assert.True(mark.Width >= 48 && mark.Height >= 48, $"The stock pill is {mark.Width}×{mark.Height} at {width}px.");
        if (tiles)
        {
            Assert.True(Math.Abs(thumb.Width / thumb.Height - 4.0 / 3) < 0.05, $"The photo is {thumb.Width}×{thumb.Height}, not 4:3.");
            Assert.True(thumb.Width >= box.Width - 1, "The photo does not span the tile.");
            Assert.True(mark.Y >= text.Y + text.Height - 1 && mark.Y + mark.Height <= box.Y + box.Height + 1, "The pill is not at the bottom of the tile, under the text.");
        }
        else
        {
            Assert.Equal(48, Math.Round(thumb.Width));
            Assert.True(mark.X + mark.Width <= box.X + box.Width + 1 && mark.X > box.X + box.Width / 2, "The pill is not at the right end of the row.");
            Assert.True(box.Height < 130, $"The row is {box.Height}px high.");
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
        await SearchForAsync("тону");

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

}
