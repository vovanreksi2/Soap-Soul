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

    private Task<RecipeDto?> GetAsync(Guid id) => Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{id}");

    private async Task<(IngredientDto Pigment, RecipeDto Recipe)> RecipeWithPigmentAsync(string name)
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Охра")));
        var recipe = await Api.SaveAsync(Recipe(Unique(name), new RecipeItemDto(pigment.Id, 3)));
        return (pigment, recipe);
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
