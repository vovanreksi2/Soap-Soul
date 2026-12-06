using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

public class RecipeScreenTests(AppFixture app) : UiTest(app)
{
    private ILocator EmptySlot(string label) => Page.Locator(".slot-empty", new() { HasText = label });

    private ILocator Item(string name) => Page.Locator(".slots .item", new() { HasText = name });

    private async Task<RecipeDto> OpenNewRecipeAsync()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Рецепт")) with { Weight = 0 });
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Expect(Page.Locator(".title-btn")).ToHaveTextAsync(recipe.Name);
        return recipe;
    }

    [Fact]
    public async Task Picking_a_mold_and_a_base_sets_weight_cost_and_saves()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 110, price: 200));
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа"), pricePerKg: 400));
        var recipe = await OpenNewRecipeAsync();
        await Expect(Page.Locator(".req")).ToContainTextAsync("Обов’язкові 0/5");

        await EmptySlot("Форма").ClickAsync();
        await Dialog("Форма").Locator(".pick", new() { HasText = mold.Name }).ClickAsync();
        await Expect(Dialog("Форма")).ToHaveCountAsync(0);
        await EmptySlot("Основа").ClickAsync();
        await Dialog("Основа").Locator(".pick", new() { HasText = soapBase.Name }).ClickAsync();
        await Expect(Dialog("Основа")).ToHaveCountAsync(0);

        // The mold's capacity became the weight and the base amount.
        await Expect(Page.Locator(".metric").First).ToHaveTextAsync("110 г");
        await Expect(Item(soapBase.Name).GetByLabel($"Кількість: {soapBase.Name}")).ToHaveValueAsync("110");
        await Expect(Page.Locator(".costbar .cost b")).ToHaveTextAsync("46 грн");
        await Expect(Page.Locator(".req")).ToContainTextAsync("Обов’язкові 2/5");


        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 2);
        Assert.Equal([new(mold.Id, 1), new(soapBase.Id, 110)], saved.Items);
        Assert.Equal(110, saved.Weight);
        await Expect(Page.Locator(".save-state")).ToHaveTextAsync("Збережено");
    }

    [Fact]
    public async Task Stepper_changes_an_amount()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Бірюза"), typicalDrops: 3));
        var recipe = await OpenNewRecipeAsync();

        await EmptySlot("Колір").ClickAsync();
        var picker = Dialog("Колір");
        await picker.Locator(".pick", new() { HasText = pigment.Name }).ClickAsync();
        await Expect(picker.Locator(".pick.on", new() { HasText = pigment.Name })).ToBeVisibleAsync();
        await picker.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        var amount = Item(pigment.Name).GetByLabel($"Кількість: {pigment.Name}");
        await Expect(amount).ToHaveValueAsync("3");
        await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        await Expect(amount).ToHaveValueAsync("4");

        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 1 && r.Items[0].Amount == 4);
        Assert.Equal(pigment.Id, saved.Items[0].IngredientId);
    }

    [Fact]
    public async Task Picker_separates_stock_from_the_catalog_and_zooms_photos()
    {
        var owned = await Api.SaveAsync(Pigment(Unique("Охра")) with { PhotoUrl = "/icon-192.png" });
        var reference = await Api.SaveAsync(Pigment(Unique("Кобальт")) with { InStock = false });
        await OpenNewRecipeAsync();

        await EmptySlot("Колір").ClickAsync();
        var picker = Dialog("Колір");
        var ownedRow = picker.Locator(".pick", new() { HasText = owned.Name });
        var referenceRow = picker.Locator(".pick", new() { HasText = reference.Name });
        await Expect(ownedRow).ToBeVisibleAsync();
        await Expect(referenceRow).ToHaveCountAsync(0);

        // Stock is set in the ingredient form, not in the picker; it moves the entry into the stock tab.
        await picker.GetByRole(AriaRole.Tab, new() { Name = "Довідник" }).ClickAsync();
        await Expect(referenceRow.GetByRole(AriaRole.Button)).ToHaveCountAsync(1); // only «Редагувати»
        await referenceRow.GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        var form = Dialog($"Редагувати: колір");
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Немає" })).ToHaveAttributeAsync("aria-pressed", "true");
        await form.GetByRole(AriaRole.Button, new() { Name = "В наявності" }).ClickAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        Assert.True((await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == reference.Id).InStock);
        await picker.GetByRole(AriaRole.Tab, new() { Name = "В наявності" }).ClickAsync();
        await Expect(referenceRow).ToBeVisibleAsync();

        // The photo opens large without picking the ingredient.
        await ownedRow.GetByRole(AriaRole.Button, new() { Name = "Збільшити фото" }).ClickAsync();
        var viewer = Dialog(owned.Name);
        await Expect(viewer.Locator("img")).ToHaveAttributeAsync("src", "/icon-192.png");
        await viewer.ClickAsync();
        await Expect(viewer).ToHaveCountAsync(0);
        await Expect(ownedRow).Not.ToHaveClassAsync(new Regex(@"\bon\b"));
    }

    [Fact]
    public async Task New_ingredient_from_the_picker_goes_into_the_catalog_and_the_recipe()
    {
        var name = Unique("Перламутр");
        var recipe = await OpenNewRecipeAsync();

        await EmptySlot("Колір").ClickAsync();
        await Dialog("Колір").GetByRole(AriaRole.Button, new() { Name = "Новий: колір" }).ClickAsync();
        var form = Dialog("Новий: колір");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Типова порція на рецепт").FillAsync("5");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("90");
        await Expect(form.Locator(".hint-box")).ToContainTextAsync("Ціна за");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати" }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast("Додано в рецепт")).ToBeVisibleAsync();
        await Dialog("Колір").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();
        await Expect(Item(name)).ToBeVisibleAsync();

        var catalog = await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");
        var created = Assert.Single(catalog!, i => i.Name == name);
        Assert.Equal(CategoryKey.Pigment, created.Category);
        Assert.Equal(90, created.PurchasePrice);
        await SavedRecipeAsync(recipe.Id, r => r.Items.SequenceEqual([new RecipeItemDto(created.Id, 5)]));
    }

    [Fact]
    public async Task Title_description_and_time_are_edited_in_place()
    {
        var recipe = await OpenNewRecipeAsync();
        var name = Unique("Вівсяне");

        await Page.Locator(".title-btn").ClickAsync();
        await Page.GetByLabel("Назва рецепта").FillAsync(name);
        await Page.GetByLabel("Назва рецепта").PressAsync("Enter");
        await Page.GetByLabel("Опис").FillAsync("З вівсяним борошном");
        await Page.Locator(".metric", new() { HasText = "хв" }).ClickAsync();
        await Page.GetByLabel("Час, хв").FillAsync("50");
        await Page.GetByLabel("Час, хв").PressAsync("Enter");

        await Expect(Page.Locator(".metric", new() { HasText = "хв" })).ToHaveTextAsync("50 хв");
        await SavedRecipeAsync(recipe.Id, r => r.Name == name && r.Description == "З вівсяним борошном" && r.TimeMinutes == 50);
        await Expect(Page).ToHaveTitleAsync($"{name} · Soap & Soul");
    }

    [Fact]
    public async Task Deleting_from_the_menu_returns_to_the_list_with_undo()
    {
        var recipe = await OpenNewRecipeAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" }).ClickAsync();
        await Dialog("Дії з рецептом").GetByRole(AriaRole.Button, new() { Name = "Видалити" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name })).ToHaveCountAsync(0);
        Assert.Equal(HttpStatusCode.NotFound, (await Api.GetAsync($"/api/recipes/{recipe.Id}")).StatusCode);

        await Toast($"„{recipe.Name}“ видалено").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Menu_creates_a_variant_and_can_be_cancelled()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Основний")));
        await RecordBatchAsync(recipe.Id, 6);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Expect(Page.Locator(".recipe-status")).ToHaveTextAsync("Варили сьогодні · 6 шт");
        await Expect(Page.Locator(".recipe-status .tag-draft")).ToHaveCountAsync(0);

        var more = Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" });
        await more.ClickAsync();
        await Dialog("Дії з рецептом").GetByRole(AriaRole.Button, new() { Name = "Скасувати" }).ClickAsync();
        await Expect(Dialog("Дії з рецептом")).ToHaveCountAsync(0);

        await more.ClickAsync();
        var menu = Dialog("Дії з рецептом");
        await Expect(menu).ToContainTextAsync("Копія-чернетка без фото й історії варіння");
        await menu.GetByRole(AriaRole.Button, new() { Name = "Створити варіант" }).ClickAsync();

        await Expect(Toast("Створено варіант")).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap/recipes/[0-9a-f-]+\\?new=true$"));
        Assert.DoesNotContain(recipe.Id.ToString(), Page.Url);
        await Expect(Page.GetByLabel("Назва рецепта")).ToHaveValueAsync(recipe.Name + " — варіант");
        await Expect(Page.Locator(".recipe-status")).ToHaveTextAsync("Чернетка");

        // Leaving the variant keeps it: it has a name of its own.
        var variantId = Guid.Parse(new Uri(Page.Url).Segments[^1]);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name + " — варіант" })).ToBeVisibleAsync();
        Assert.Equal(HttpStatusCode.OK, (await Api.GetAsync($"/api/recipes/{variantId}")).StatusCode);
    }

    [Fact]
    public async Task Untouched_new_recipe_is_discarded_on_leaving()
    {
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Page.Locator(".swipe", new() { HasText = "Новий рецепт" })).ToHaveCountAsync(0);
        Assert.Equal(HttpStatusCode.NotFound, (await Api.GetAsync($"/api/recipes/{id}")).StatusCode);
    }

    [Fact]
    public async Task New_recipe_reloaded_is_still_discarded_and_does_not_open_its_name_again()
    {
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);

        await Page.ReloadAsync(); // e.g. Android closed the app in the background

        await Expect(Page.Locator(".title-btn")).ToHaveTextAsync("Новий рецепт");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        Assert.Equal(HttpStatusCode.NotFound, (await Api.GetAsync($"/api/recipes/{id}")).StatusCode);
    }

    [Fact]
    public async Task New_recipe_survives_when_named_and_left_at_once_or_filled_in_elsewhere()
    {
        // Named, then left before the auto-save delay is over.
        var name = Unique("Одразу");
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var named = Guid.Parse(new Uri(Page.Url).Segments[^1]);
        await Page.GetByLabel("Назва рецепта").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Page.Locator(".swipe", new() { HasText = name })).ToBeVisibleAsync();
        await SavedRecipeAsync(named, r => r.Name == name);

        // Still untouched here, but filled in on another device meanwhile.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var other = Guid.Parse(new Uri(Page.Url).Segments[^1]);
        var current = (await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{other}"))!;
        await Api.SaveAsync(current with { Name = Unique("З планшета") });
        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        Assert.Equal(HttpStatusCode.OK, (await Api.GetAsync($"/api/recipes/{other}")).StatusCode);
    }

    [Fact]
    public async Task New_recipe_with_only_its_time_set_is_kept()
    {
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);
        await Page.GetByLabel("Назва рецепта").PressAsync("Escape");
        await Page.Locator(".metric", new() { HasText = "хв" }).ClickAsync();
        await Page.GetByLabel("Час, хв").FillAsync("40");
        await Page.GetByLabel("Час, хв").PressAsync("Enter");
        await Expect(Page.Locator(".metric", new() { HasText = "хв" })).ToHaveTextAsync("40 хв");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await SavedRecipeAsync(id, r => r.TimeMinutes == 40);
        await Api.DeleteAsync($"/api/recipes/{id}"); // a «Новий рецепт» left in the list would confuse the other tests
    }

    [Fact]
    public async Task Browser_back_also_discards_an_untouched_new_recipe()
    {
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);

        await Page.GoBackAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((await Api.GetAsync($"/api/recipes/{id}")).StatusCode != HttpStatusCode.NotFound)
        {
            Assert.True(DateTime.UtcNow < deadline, "The untouched recipe was not discarded.");
            await Task.Delay(200);
        }
    }

    [Fact]
    public async Task Undo_after_deleting_brings_back_the_last_edit()
    {
        var recipe = await OpenNewRecipeAsync();

        await Page.GetByLabel("Опис").FillAsync("Щойно дописано");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" }).ClickAsync();
        await Dialog("Дії з рецептом").GetByRole(AriaRole.Button, new() { Name = "Видалити" }).ClickAsync();
        await Toast($"„{recipe.Name}“ видалено").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name })).ToBeVisibleAsync();
        await SavedRecipeAsync(recipe.Id, r => r.Description == "Щойно дописано");
    }

    [Fact]
    public async Task Cost_bar_names_the_empty_required_slots_and_items_say_what_is_out_of_stock()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 100, price: 100) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Неповний"), new RecipeItemDto(mold.Id, 1)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Expect(Page.Locator(".costbar .missing")).ToHaveTextAsync("Не обрано: основа, колір, екстракт, пакування");
        await Expect(Item(mold.Name).Locator(".item-warn")).ToHaveTextAsync("Немає в наявності");
        await Expect(Page.Locator(".recipe-status .tag-draft")).ToHaveTextAsync("Чернетка");
    }

    [Fact]
    public async Task Ingredient_delete_names_how_many_recipes_lose_it()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Індиго")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Синє"), new RecipeItemDto(pigment.Id, 2)));
        await Api.SaveAsync(Recipe(Unique("Теж синє"), new RecipeItemDto(pigment.Id, 2)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        await Dialog("Колір").Locator(".pick", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        await Dialog("Редагувати: колір").GetByRole(AriaRole.Button, new() { Name = "Видалити інгредієнт" }).ClickAsync();

        await Expect(Dialog("Видалити інгредієнт?")).ToContainTextAsync($"„{pigment.Name}“ зникне з довідника і з 2 рецептів.");
    }

    [Fact]
    public async Task Item_controls_are_44px_on_a_tablet()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Бузок")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Планшет"), new RecipeItemDto(pigment.Id, 2)));
        await Page.SetViewportSizeAsync(800, 1280);
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        foreach (var name in new[] { "Менше", "Більше", "Прибрати" })
        {
            var box = (await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = name }).BoundingBoxAsync())!;
            Assert.True(box.Width >= 44 && box.Height >= 44, $"«{name}» is {box.Width}×{box.Height}.");
        }
    }

    private async Task RecordBatchAsync(Guid recipeId, int pieces) =>
        (await Api.PutAsJsonAsync($"/api/recipes/{recipeId}/batches/{Guid.CreateVersion7()}", new BatchRequest(pieces))).EnsureSuccessStatusCode();

    [Fact]
    public async Task Unknown_recipe_shows_a_way_back()
    {
        await OpenAsync($"/soap/recipes/{Guid.CreateVersion7()}");

        await Expect(Page.GetByText("Рецепт не знайдено.")).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "До списку" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
    }
}
