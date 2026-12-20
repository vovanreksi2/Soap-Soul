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
    public async Task When_a_mold_and_a_base_are_picked_Then_weight_and_cost_are_set_and_saved()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 110, price: 200));
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа"), pricePerKg: 400));
        var recipe = await OpenNewRecipeAsync();
        await Expect(Page.Locator(".slot-empty")).ToHaveCountAsync(6); // mold, base, colour, fragrance, essential oil, packaging (both aromas are empty until one is chosen); the extract is optional

        await EmptySlot("Форма").ClickAsync();
        await Dialog("Форма").Locator(".pf-item", new() { HasText = mold.Name }).ClickAsync();
        await Expect(Dialog("Форма")).ToHaveCountAsync(0);
        await EmptySlot("Основа").ClickAsync();
        await Dialog("Основа").Locator(".pf-item", new() { HasText = soapBase.Name }).ClickAsync();
        await Expect(Dialog("Основа")).ToHaveCountAsync(0);

        // The mold's capacity became the weight and the base amount.
        await Expect(Page.Locator(".metric").First.Locator(".metric-body > span")).ToHaveTextAsync("110 г");
        await Expect(Item(soapBase.Name).GetByLabel($"Кількість: {soapBase.Name}")).ToContainTextAsync("110");
        await Expect(Page.Locator(".costbar .cost b")).ToHaveTextAsync("46 грн");
        await Expect(Page.Locator(".slot-empty")).ToHaveCountAsync(4);


        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 2);
        Assert.Equal([new(mold.Id, 1), new(soapBase.Id, 110)], saved.Items);
        Assert.Equal(110, saved.Weight);
        await Expect(Page.Locator(".save-state")).ToHaveTextAsync("Збережено");
    }

    [Fact]
    public async Task When_slots_are_empty_Then_they_are_dashed_without_a_mandatory_word_or_counter()
    {
        await OpenNewRecipeAsync();

        await Expect(Page.Locator(".slot-empty").First).ToBeVisibleAsync();
        await Expect(Page.Locator(".section-head")).ToHaveTextAsync("Склад");
        await Expect(Page.Locator(".req")).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Обов’язков")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".costbar .missing")).ToContainTextAsync("Не обрано:"); // «Не обрано: …» under «Зварити» stays
    }

    [Fact]
    public async Task When_the_stepper_is_used_Then_the_amount_changes()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Бірюза"), typicalDrops: 3));
        var recipe = await OpenNewRecipeAsync();

        await EmptySlot("Барвник").ClickAsync();
        var picker = Dialog("Барвник");
        await picker.Locator(".pf-item", new() { HasText = pigment.Name }).ClickAsync();
        await Expect(picker.Locator(".pf-item.on", new() { HasText = pigment.Name })).ToBeVisibleAsync();
        await picker.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        var amount = Item(pigment.Name).GetByLabel($"Кількість: {pigment.Name}");
        await Expect(amount).ToContainTextAsync("3");
        await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        await Expect(amount).ToContainTextAsync("4");

        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 1 && r.Items[0].Amount == 4);
        Assert.Equal(pigment.Id, saved.Items[0].IngredientId);
    }

    [Fact]
    public async Task When_the_picker_opens_Then_stock_and_the_reference_are_groups_and_a_tap_on_a_photo_picks()
    {
        var owned = await Api.SaveAsync(Pigment(Unique("Охра")) with { PhotoUrl = "/icon-192.png" });
        var reference = await Api.SaveAsync(Pigment(Unique("Кобальт")) with { InStock = false });
        await OpenNewRecipeAsync();

        await EmptySlot("Барвник").ClickAsync();
        var picker = Dialog("Барвник");
        var ownedRow = picker.Locator(".pf-item", new() { HasText = owned.Name });
        var referenceRow = picker.Locator(".pf-item", new() { HasText = reference.Name });
        await Expect(ownedRow).ToBeVisibleAsync();
        await Expect(referenceRow).ToBeVisibleAsync();
        await Expect(ownedRow).ToHaveAttributeAsync("data-state", "instock");
        await Expect(referenceRow).ToHaveAttributeAsync("data-state", "orderable");
        await Expect(picker.Locator(".pf-group").First).ToHaveAttributeAsync("data-group", "instock");

        // Stock is set by the row's pill or in the ingredient form; the row keeps its place and its pill follows the new state.
        await Expect(referenceRow.GetByRole(AriaRole.Button)).ToHaveCountAsync(2); // «Редагувати» and «Треба замовити»
        await referenceRow.GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        var form = Dialog("· Барвник");
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Можна замовити" })).ToHaveAttributeAsync("aria-pressed", "true");
        await form.GetByRole(AriaRole.Button, new() { Name = "В наявності" }).ClickAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        Assert.True((await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == reference.Id).InStock);
        await Expect(referenceRow).ToHaveAttributeAsync("data-state", "instock");
        await Expect(referenceRow.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true })).ToBeVisibleAsync();

        await Expect(ownedRow.GetByRole(AriaRole.Button, new() { Name = "Збільшити фото" })).ToHaveCountAsync(0);
        await ownedRow.ScrollIntoViewIfNeededAsync();
        var photo = (await ownedRow.Locator(".thumb").BoundingBoxAsync())!;
        await Page.Mouse.ClickAsync(photo.X + photo.Width / 2, photo.Y + photo.Height / 2);
        await Expect(ownedRow).ToHaveClassAsync(new Regex(@"\bon\b"));
        await Expect(Dialog(owned.Name)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_an_ingredient_is_added_from_the_picker_Then_it_goes_into_the_catalog_and_the_recipe()
    {
        var name = Unique("Перламутр");
        var recipe = await OpenNewRecipeAsync();

        await EmptySlot("Барвник").ClickAsync();
        await Dialog("Барвник").GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Барвник");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("5");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("90");
        await Expect(form.Locator(".hint-box")).ToContainTextAsync("Ціна за");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast($"Додано: {name}")).ToBeVisibleAsync();
        await Dialog("Барвник").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();
        await Expect(Item(name)).ToBeVisibleAsync();

        var catalog = await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");
        var created = Assert.Single(catalog!, i => i.Name == name);
        Assert.Equal(CategoryKey.Pigment, created.Category);
        Assert.Equal(90, created.ChosenPack()!.Price);
        await SavedRecipeAsync(recipe.Id, r => r.Items.SequenceEqual([new RecipeItemDto(created.Id, 5)]));
    }

    [Fact]
    public async Task When_the_title_description_or_time_is_tapped_Then_it_is_edited_in_place()
    {
        var recipe = await OpenNewRecipeAsync();
        var name = Unique("Вівсяне");

        await Page.Locator(".title-btn").ClickAsync();
        await Page.GetByLabel("Назва рецепта").FillAsync(name);
        await Page.GetByLabel("Назва рецепта").PressAsync("Enter");
        await Page.GetByLabel("Опис").FillAsync("З вівсяним борошном");
        await Page.Locator(".metric", new() { HasText = "хв" }).ClickAsync();
        await Page.GetByLabel("Час партії, хв").FillAsync("50");
        await Page.GetByLabel("Час партії, хв").PressAsync("Enter");

        await Expect(Page.Locator(".metric", new() { HasText = "хв" }).Locator(".metric-body > span")).ToHaveTextAsync("50 хв");
        await SavedRecipeAsync(recipe.Id, r => r.Name == name && r.Description == "З вівсяним борошном" && r.TimeMinutes == 50);
        await Expect(Page).ToHaveTitleAsync($"{name} · Soap & Soul");
    }

    [Fact]
    public async Task When_a_name_ending_with_a_space_is_auto_saved_Then_the_space_stays_and_typing_goes_on_after_it()
    {
        var recipe = await OpenNewRecipeAsync();
        var name = Unique("Лавандове");
        await Page.Locator(".title-btn").ClickAsync();
        var title = Page.GetByLabel("Назва рецепта");

        await title.FillAsync(name + " ");
        await SavedRecipeAsync(recipe.Id, r => r.Name == name); // the server trims the name
        await Expect(Page.Locator(".save-state")).ToHaveTextAsync("Збережено");

        await Expect(title).ToHaveValueAsync(name + " ");
        await title.PressSequentiallyAsync("з медом");
        await Expect(title).ToHaveValueAsync(name + " з медом");
        await SavedRecipeAsync(recipe.Id, r => r.Name == name + " з медом");
    }

    [Fact]
    public async Task When_a_candle_recipe_is_open_Then_it_shows_no_weight_and_its_container_sets_none()
    {
        var jar = await Api.SaveAsync(Container(Unique("Склянка"), grams: 170));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Без ваги"), new RecipeItemDto(wax.Id, 0)));
        await OpenAsync($"/candle/recipes/{recipe.Id}");
        await Expect(Page.Locator(".title-btn")).ToHaveTextAsync(recipe.Name);

        // A candle has no weight (decision 18): only the time of a batch is left among the metrics.
        await Expect(Page.Locator(".metric")).ToHaveCountAsync(1);
        await Expect(Page.Locator(".metric small")).ToHaveTextAsync("Час партії");
        await Expect(Page.GetByText("Вага 1 шт")).ToHaveCountAsync(0);

        await EmptySlot("Ємність").ClickAsync();
        await Dialog("Ємність").Locator(".pf-item", new() { HasText = jar.Name }).ClickAsync();

        await SavedRecipeAsync(recipe.Id, r => r.Items.Any(i => i.IngredientId == jar.Id) && r.Items.Single(i => i.IngredientId == wax.Id).Amount == 170 && r.Weight is null);
        await Expect(Page.Locator(".metric")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task When_the_weight_is_cleared_while_typing_Then_it_is_not_set_to_zero()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Вага")));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        var metric = Page.Locator(".metric").First;
        var weight = Page.GetByLabel("Вага 1 шт", new() { Exact = true });

        await metric.ClickAsync();
        await weight.FillAsync("");
        await Expect(weight).ToHaveValueAsync("");
        await Expect(Page.Locator(".save-state")).ToHaveTextAsync("Збережено");
        await weight.PressAsync("Enter");
        await Expect(metric.Locator(".metric-body > span")).ToHaveTextAsync("100 г");

        await metric.ClickAsync();
        await weight.FillAsync("120");
        await weight.PressAsync("Enter");
        await Expect(metric.Locator(".metric-body > span")).ToHaveTextAsync("120 г");
        await SavedRecipeAsync(recipe.Id, r => r.Weight == 120);
    }

    [Fact]
    public async Task When_an_existing_name_is_opened_for_editing_Then_the_caret_is_at_its_end_and_nothing_is_selected()
    {
        var recipe = await OpenNewRecipeAsync();

        await Page.Locator(".title-btn").ClickAsync();

        var title = Page.GetByLabel("Назва рецепта");
        await Expect(title).ToBeFocusedAsync();
        var selection = await title.EvaluateAsync<int[]>("e => [e.selectionStart, e.selectionEnd]");
        Assert.Equal(recipe.Name.Length, selection[0]);
        Assert.Equal(recipe.Name.Length, selection[1]);
    }

    [Fact]
    public async Task When_a_new_recipe_opens_Then_its_whole_name_is_selected_so_typing_replaces_it()
    {
        var name = Unique("Липове");
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        var title = Page.GetByLabel("Назва рецепта");
        await Expect(title).ToBeFocusedAsync();
        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);

        var selection = await title.EvaluateAsync<int[]>("e => [e.selectionStart, e.selectionEnd]");
        Assert.Equal(0, selection[0]);
        Assert.Equal((await title.InputValueAsync()).Length, selection[1]);
        await title.PressSequentiallyAsync(name);

        await Expect(title).ToHaveValueAsync(name);
        await SavedRecipeAsync(id, r => r.Name == name);
    }

    [Fact]
    public async Task When_optional_ingredients_are_added_Then_they_go_after_the_required_ones_in_the_order_added_and_undo_keeps_it()
    {
        var jar = await Api.SaveAsync(Container(Unique("Склянка")));
        var wick = await Api.SaveAsync(CandleItem(CategoryKey.Wick, Unique("Ґніт"), MeasureUnit.Piece));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var scent = await Api.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Запашка"), MeasureUnit.Gram, 14));
        var label = await Api.SaveAsync(CandleItem(CategoryKey.Packaging, Unique("Етикетка"), MeasureUnit.Piece));
        var gloves = await Api.SaveAsync(CandleItem(CategoryKey.Tools, Unique("Рукавички"), MeasureUnit.Pair));
        var mask = await Api.SaveAsync(CandleItem(CategoryKey.Tools, Unique("Маска"), MeasureUnit.Piece));
        var dye = await Api.SaveAsync(CandleItem(CategoryKey.Dye, Unique("Барвник"), MeasureUnit.Gram, 0.5m));
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Порядок"), new RecipeItemDto(jar.Id, 1), new RecipeItemDto(wick.Id, 1),
            new RecipeItemDto(wax.Id, 170), new RecipeItemDto(scent.Id, 14), new RecipeItemDto(label.Id, 1)));
        await OpenAsync($"/candle/recipes/{recipe.Id}");
        var names = Page.Locator(".slots .item .item-name");
        async Task PickAsync(ILocator button, string category, string name)
        {
            await button.ClickAsync();
            var picker = Dialog(category);
            await picker.Locator(".pf-item", new() { HasText = name }).ClickAsync();
            await picker.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();
            await Expect(picker).ToHaveCountAsync(0);
        }

        await PickAsync(Page.Locator(".recipe-parts > .extras .extra", new() { HasText = "Витратні матеріали" }), "Витратні матеріали", gloves.Name);
        await PickAsync(Page.Locator(".recipe-parts > .extras .extra", new() { HasText = "Барвник" }), "Барвник", dye.Name);
        await PickAsync(Page.Locator(".slot .add-more", new() { HasText = "Ще витратні матеріали" }), "Витратні матеріали", mask.Name);

        await Expect(names).ToHaveTextAsync([jar.Name, wick.Name, wax.Name, scent.Name, label.Name, gloves.Name, mask.Name, dye.Name]);
        await SavedRecipeAsync(recipe.Id, r => r.Items.Select(i => i.IngredientId)
            .SequenceEqual([jar.Id, wick.Id, wax.Id, scent.Id, label.Id, gloves.Id, dye.Id, mask.Id]));

        await Item(gloves.Name).GetByRole(AriaRole.Button, new() { Name = "Прибрати" }).ClickAsync();
        await Expect(names).ToHaveTextAsync([jar.Name, wick.Name, wax.Name, scent.Name, label.Name, dye.Name, mask.Name]);
        await Toast($"Прибрано: {gloves.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(names).ToHaveTextAsync([jar.Name, wick.Name, wax.Name, scent.Name, label.Name, gloves.Name, mask.Name, dye.Name]);
    }

    [Fact]
    public async Task When_deleting_from_the_menu_Then_the_list_opens_with_undo()
    {
        var recipe = await OpenNewRecipeAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" }).ClickAsync();
        await Dialog("Дії з рецептом").GetByRole(AriaRole.Button, new() { Name = "Видалити" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name })).ToHaveCountAsync(0);
        Assert.Equal(HttpStatusCode.NotFound, (await Api.GetAsync($"/api/recipes/{recipe.Id}")).StatusCode);

        await Toast($"Видалено: {recipe.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task When_the_menu_is_opened_Then_it_duplicates_the_recipe_or_can_be_cancelled()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Основний")));
        await RecordBatchAsync(recipe.Id, 6);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Expect(Page.Locator(".recipe-status")).ToHaveTextAsync("Варили сьогодні · 6 шт");
        await Expect(Page.Locator(".recipe-status.is-draft")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".recipe-status .tag-draft")).ToHaveCountAsync(0);

        var more = Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" });
        await more.ClickAsync();
        await Dialog("Дії з рецептом").GetByRole(AriaRole.Button, new() { Name = "Скасувати" }).ClickAsync();
        await Expect(Dialog("Дії з рецептом")).ToHaveCountAsync(0);

        await more.ClickAsync();
        var menu = Dialog("Дії з рецептом");
        await Expect(menu).ToContainTextAsync("Копія-чернетка без фото й історії варіння");
        await menu.GetByRole(AriaRole.Button, new() { Name = "Дублювати" }).ClickAsync();

        await Expect(Toast("Створено копію")).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap/recipes/[0-9a-f-]+\\?new=true$"));
        Assert.DoesNotContain(recipe.Id.ToString(), Page.Url);
        await Expect(Page.GetByLabel("Назва рецепта")).ToHaveValueAsync(recipe.Name + " — копія");
        await Expect(Page.Locator(".recipe-status")).ToHaveTextAsync("Чернетка до першої партії");
        await Expect(Page.Locator(".recipe-status.is-draft i.ph-flask")).ToBeVisibleAsync();
        await Expect(Page.Locator(".recipe-status .tag-draft")).ToHaveCountAsync(0);

        // Leaving the copy keeps it: it has a name of its own.
        var copyId = Guid.Parse(new Uri(Page.Url).Segments[^1]);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name + " — копія" })).ToBeVisibleAsync();
        Assert.Equal(HttpStatusCode.OK, (await Api.GetAsync($"/api/recipes/{copyId}")).StatusCode);
    }

    [Fact]
    public async Task When_the_photo_is_tapped_on_a_touch_screen_Then_the_camera_and_the_gallery_are_offered()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Фото")));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        // Android Chrome shows only the photo picker for a plain file input: the camera needs its own input.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Змінити фото" }).ClickAsync();
        var sheet = Dialog("Змінити фото");
        var camera = sheet.Locator("label", new() { HasText = "Зробити фото" });
        await Expect(camera).ToBeVisibleAsync();
        await Expect(sheet.Locator("label", new() { HasText = "Обрати з галереї" })).ToBeVisibleAsync();
        var cameraInput = Page.Locator($"#{await camera.GetAttributeAsync("for")}");
        await Expect(cameraInput).ToHaveAttributeAsync("capture", "environment");

        var jpeg = await Page.EvaluateAsync<string>("""
            () => { const c = document.createElement('canvas'); c.width = 64; c.height = 48;
                    return c.toDataURL('image/jpeg').split(',')[1]; }
            """);
        await cameraInput.SetInputFilesAsync(new FilePayload { Name = "camera.jpg", MimeType = "image/jpeg", Buffer = Convert.FromBase64String(jpeg) });

        await Expect(sheet).ToHaveCountAsync(0);
        await Expect(Page.Locator(".hero-photo .lighten img")).ToHaveCountAsync(1);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{recipe.Id}"))!.PhotoUrl is null)
        {
            Assert.True(DateTime.UtcNow < deadline, "The photo was not saved");
            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task When_leaving_an_untouched_new_recipe_Then_it_is_discarded()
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
    public async Task When_a_new_recipe_is_reloaded_Then_it_is_still_discarded_and_its_name_does_not_open_again()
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
    public async Task When_a_new_recipe_is_named_and_left_at_once_or_filled_in_elsewhere_Then_it_is_kept()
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
    public async Task When_a_new_recipe_has_only_its_time_set_Then_it_is_kept()
    {
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Новий рецепт" }).ClickAsync();
        await Expect(Page.GetByLabel("Назва рецепта")).ToBeFocusedAsync();
        var id = Guid.Parse(new Uri(Page.Url).Segments[^1]);
        await Page.GetByLabel("Назва рецепта").PressAsync("Escape");
        await Expect(Page.GetByLabel("Назва рецепта")).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{id}"));
        await Page.Locator(".metric", new() { HasText = "хв" }).ClickAsync();
        await Page.GetByLabel("Час партії, хв").FillAsync("40");
        await Page.GetByLabel("Час партії, хв").PressAsync("Enter");
        await Expect(Page.Locator(".metric", new() { HasText = "хв" }).Locator(".metric-body > span")).ToHaveTextAsync("40 хв");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await SavedRecipeAsync(id, r => r.TimeMinutes == 40);
        await Api.DeleteAsync($"/api/recipes/{id}"); // a «Новий рецепт» left in the list would confuse the other tests
    }

    [Fact]
    public async Task When_browser_back_leaves_an_untouched_new_recipe_Then_it_is_discarded()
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
    public async Task When_a_delete_is_undone_Then_the_last_edit_comes_back()
    {
        var recipe = await OpenNewRecipeAsync();

        await Page.GetByLabel("Опис").FillAsync("Щойно дописано");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" }).ClickAsync();
        await Dialog("Дії з рецептом").GetByRole(AriaRole.Button, new() { Name = "Видалити" }).ClickAsync();
        await Toast($"Видалено: {recipe.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Page.Locator(".swipe", new() { HasText = recipe.Name })).ToBeVisibleAsync();
        await SavedRecipeAsync(recipe.Id, r => r.Description == "Щойно дописано");
    }

    [Fact]
    public async Task When_required_slots_are_empty_or_items_are_out_of_stock_Then_the_cost_bar_and_the_items_say_so()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Форма"), capacity: 100, price: 100) with { InStock = false });
        var recipe = await Api.SaveAsync(Recipe(Unique("Неповний"), new RecipeItemDto(mold.Id, 1)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Expect(Page.Locator(".costbar .missing")).ToHaveTextAsync("Не обрано: основа, барвник, запашка або ефірна олія, пакування");
        await Expect(Item(mold.Name).Locator(".item-warn")).ToHaveTextAsync("Немає в наявності");
        await Expect(Page.Locator(".recipe-status.is-draft")).ToHaveTextAsync("Чернетка до першої партії");
    }

    [Fact]
    public async Task When_a_candle_has_neither_a_container_nor_a_mold_Then_both_are_empty_slots_and_one_of_them_is_missing()
    {
        var mold = await Api.SaveAsync(CandleMold(Unique("Форма"), grams: 120));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка"), new RecipeItemDto(wax.Id, 100)));
        await OpenAsync($"/candle/recipes/{recipe.Id}");
        var extras = Page.Locator(".recipe-parts > .extras .extra");

        await Expect(EmptySlot("Ємність")).ToBeVisibleAsync();
        await Expect(EmptySlot("Форма")).ToBeVisibleAsync();
        await Expect(Page.Locator(".costbar .missing")).ToContainTextAsync("ємність або форма");

        await EmptySlot("Форма").ClickAsync();
        await Dialog("Форма").Locator(".pf-item", new() { HasText = mold.Name }).ClickAsync();
        await Expect(Dialog("Форма")).ToHaveCountAsync(0);

        await Expect(Item(mold.Name)).ToHaveCountAsync(1);
        await Expect(EmptySlot("Ємність")).ToHaveCountAsync(0);
        await Expect(extras.Filter(new() { HasText = "Ємність" })).ToBeVisibleAsync();
        await Expect(Page.Locator(".costbar .missing")).Not.ToContainTextAsync("ємність");
        // The wax follows the mold's capacity.
        await SavedRecipeAsync(recipe.Id, r => r.Items.Any(i => i.IngredientId == mold.Id) && r.Items.Contains(new(wax.Id, 120)));
    }

    [Fact]
    public async Task When_a_mold_is_picked_in_a_candle_with_a_container_Then_it_replaces_the_container_and_the_toast_brings_it_back()
    {
        var jar = await Api.SaveAsync(Container(Unique("Склянка"), grams: 170));
        var mold = await Api.SaveAsync(CandleMold(Unique("Форма"), grams: 120));
        var wax = await Api.SaveAsync(Wax(Unique("Віск")));
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Заміна ємності"), new RecipeItemDto(jar.Id, 1), new RecipeItemDto(wax.Id, 170)) with { Weight = 170 });
        await OpenAsync($"/candle/recipes/{recipe.Id}");

        await Page.Locator(".recipe-parts > .extras .extra", new() { HasText = "Форма" }).ClickAsync();
        await Dialog("Форма").Locator(".pf-item", new() { HasText = mold.Name }).ClickAsync();

        await Expect(Toast($"Замінено: {jar.Name} → {mold.Name}")).ToBeVisibleAsync();
        await Expect(Item(jar.Name)).ToHaveCountAsync(0);
        await Expect(Item(mold.Name)).ToHaveCountAsync(1);
        await SavedRecipeAsync(recipe.Id, r => r.Items.All(i => i.IngredientId != jar.Id) && r.Items.Contains(new(wax.Id, 120)));

        await Toast($"Замінено: {jar.Name} → {mold.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Item(jar.Name)).ToHaveCountAsync(1);
        await Expect(Item(mold.Name)).ToHaveCountAsync(0);
        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Any(i => i.IngredientId == jar.Id));
        Assert.Contains(new RecipeItemDto(wax.Id, 170), saved.Items);
    }

    [Fact]
    public async Task When_a_soap_has_no_aroma_Then_both_are_empty_slots_and_after_an_essential_oil_the_fragrance_is_offered_as_optional()
    {
        var oil = await Api.SaveAsync(EssentialOil(Unique("Розмарин")));
        var recipe = await OpenNewRecipeAsync();
        var extras = Page.Locator(".recipe-parts > .extras .extra");

        await Expect(EmptySlot("Запашка")).ToBeVisibleAsync();
        await Expect(EmptySlot("Ефірна олія")).ToBeVisibleAsync();
        await Expect(extras.Filter(new() { HasText = "Запашка" })).ToHaveCountAsync(0);
        await Expect(Page.Locator(".costbar .missing")).ToContainTextAsync("запашка або ефірна олія");

        await EmptySlot("Ефірна олія").ClickAsync();
        await Dialog("Ефірна олія").Locator(".pf-item", new() { HasText = oil.Name }).ClickAsync();
        await Dialog("Ефірна олія").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        await Expect(Item(oil.Name)).ToHaveCountAsync(1);
        await Expect(Page.Locator(".slot-empty", new() { HasText = "Запашка" })).ToHaveCountAsync(0);
        await Expect(Page.Locator(".slot-empty", new() { HasText = "Ефірна олія" })).ToHaveCountAsync(0);
        await Expect(extras.Filter(new() { HasText = "Запашка" })).ToBeVisibleAsync();
        await Expect(Page.Locator(".costbar .missing")).Not.ToContainTextAsync("запашка");
        await SavedRecipeAsync(recipe.Id, r => r.Items.Any(i => i.IngredientId == oil.Id));
    }

    [Fact]
    public async Task When_an_ingredient_is_deleted_from_its_form_Then_it_goes_at_once_and_the_toast_brings_it_back_with_its_place()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Індиго")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Синє"), new RecipeItemDto(pigment.Id, 2)));
        var other = await Api.SaveAsync(Recipe(Unique("Теж синє"), new RecipeItemDto(pigment.Id, 3)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        await Dialog("Барвник").Locator(".pf-item", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        await Dialog("· Барвник").GetByRole(AriaRole.Button, new() { Name = "Видалити інгредієнт" }).ClickAsync();

        // No confirmation: the ingredient is gone, its places in recipes are hidden, the toast offers «Повернути».
        await Expect(Dialog("· Барвник")).ToHaveCountAsync(0);
        await Expect(Toast($"Видалено: {pigment.Name}")).ToBeVisibleAsync();
        await Expect(Item(pigment.Name)).ToHaveCountAsync(0);
        Assert.Empty((await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{other.Id}"))!.Items);

        await Toast($"Видалено: {pigment.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Item(pigment.Name)).ToHaveCountAsync(1);
        Assert.Equal([new(pigment.Id, 3)], (await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{other.Id}"))!.Items);
        Assert.Equal([new(pigment.Id, 2)], (await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{recipe.Id}"))!.Items);
        // The editor took the restored copy, so the next edit is not a conflict.
        await Dialog("Барвник").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();
        await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 1 && r.Items[0].Amount > 2);
        await Expect(Toast("змінили на іншому пристрої")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_an_existing_ingredient_is_saved_Then_the_toast_brings_the_previous_values_back()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Кармін")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Рожеве"), new RecipeItemDto(pigment.Id, 2)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        await Dialog("Барвник").Locator(".pf-item", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        var form = Dialog("· Барвник");
        var renamed = pigment.Name + " новий";
        await form.GetByLabel("Назва").FillAsync(renamed);
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

        await Expect(Toast($"Збережено: {renamed}")).ToBeVisibleAsync();
        Assert.Equal(renamed, (await SavedIngredientAsync(pigment)).Name);

        await Toast($"Збережено: {renamed}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await WaitAsync(async () => (await SavedIngredientAsync(pigment)).Name == pigment.Name,
            "The ingredient kept the new name.");
    }

    [Fact]
    public async Task When_an_item_is_removed_Then_the_toast_names_it_and_brings_it_back_without_undoing_later_edits()
    {
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var pigment = await Api.SaveAsync(Pigment(Unique("Охра")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Прибрати"), new RecipeItemDto(soapBase.Id, 100), new RecipeItemDto(pigment.Id, 2)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Прибрати" }).ClickAsync();

        await Expect(Item(pigment.Name)).ToHaveCountAsync(0);
        await Expect(Toast($"Прибрано: {pigment.Name}")).ToBeVisibleAsync();

        await Item(soapBase.Name).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync(); // a later edit
        await Toast($"Прибрано: {pigment.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Item(pigment.Name)).ToHaveCountAsync(1);
        // Both survive: the item is back and the amount edited after the removal stays.
        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 2 && r.Items.Single(x => x.IngredientId == soapBase.Id).Amount > 100);
        Assert.Contains(saved.Items, x => x.IngredientId == pigment.Id);
    }

    [Fact]
    public async Task When_a_single_item_is_replaced_Then_the_toast_brings_back_the_old_one_and_the_weight_it_overwrote()
    {
        var mold = await Api.SaveAsync(Mold(Unique("Стара форма"), capacity: 110, price: 200));
        var newer = await Api.SaveAsync(Mold(Unique("Нова форма"), capacity: 80, price: 100));
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Заміна"), new RecipeItemDto(mold.Id, 1), new RecipeItemDto(soapBase.Id, 110)) with { Weight = 110 });
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(mold.Name).Locator(".item-main").ClickAsync();
        await Dialog("Форма").Locator(".pf-item", new() { HasText = newer.Name }).ClickAsync();

        await Expect(Toast($"Замінено: {mold.Name} → {newer.Name}")).ToBeVisibleAsync();
        await Expect(Page.Locator(".metric").First.Locator(".metric-body > span")).ToHaveTextAsync("80 г");

        await Toast($"Замінено: {mold.Name} → {newer.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Item(mold.Name)).ToHaveCountAsync(1);
        await Expect(Item(newer.Name)).ToHaveCountAsync(0);
        await Expect(Page.Locator(".metric").First.Locator(".metric-body > span")).ToHaveTextAsync("110 г");
        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Any(i => i.IngredientId == mold.Id));
        Assert.Equal(110, saved.Weight);
        Assert.Equal(110, saved.Items.Single(i => i.IngredientId == soapBase.Id).Amount);
    }

    [Fact]
    public async Task When_the_photo_is_replaced_Then_the_toast_brings_back_the_old_photo()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Фото двічі")));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        var jpeg = await Page.EvaluateAsync<string>("""
            () => { const c = document.createElement('canvas'); c.width = 64; c.height = 48;
                    return c.toDataURL('image/jpeg').split(',')[1]; }
            """);
        async Task PickAsync(string name)
        {
            await Page.GetByRole(AriaRole.Button, new() { Name = "Змінити фото" }).ClickAsync();
            var sheet = Dialog("Змінити фото");
            var camera = sheet.Locator("label", new() { HasText = "Зробити фото" });
            await Page.Locator($"#{await camera.GetAttributeAsync("for")}")
                .SetInputFilesAsync(new FilePayload { Name = name, MimeType = "image/jpeg", Buffer = Convert.FromBase64String(jpeg) });
            await Expect(sheet).ToHaveCountAsync(0);
        }

        await PickAsync("first.jpg");
        var first = (await SavedRecipeAsync(recipe.Id, r => r.PhotoUrl is not null)).PhotoUrl;
        await Expect(Toast("Фото замінено")).ToHaveCountAsync(0); // the first photo replaces nothing

        await PickAsync("second.jpg");
        await Expect(Toast("Фото замінено")).ToBeVisibleAsync();
        await SavedRecipeAsync(recipe.Id, r => r.PhotoUrl != first);

        await Toast("Фото замінено").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await SavedRecipeAsync(recipe.Id, r => r.PhotoUrl == first);
    }

    [Fact]
    public async Task When_additional_materials_are_added_Then_they_are_counted_in_pieces_and_saved()
    {
        var luffa = await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.AdditionalMaterials, Unique("Люфа"), MeasureUnit.Piece, 1, Packs(10, 150), null, 1, null));
        var recipe = await Api.SaveAsync(Recipe(Unique("Мило з люфою")));
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Page.Locator(".extra:not(.chip-add)", new() { HasText = "Додаткові матеріали" }).ClickAsync();
        await Dialog("Додаткові матеріали").Locator(".pf-item", new() { HasText = luffa.Name }).ClickAsync();
        await Dialog("Додаткові матеріали").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        var amount = Item(luffa.Name).GetByLabel($"Кількість: {luffa.Name}");
        await Expect(amount).ToHaveTextAsync("1шт");
        await Item(luffa.Name).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        await Expect(amount).ToHaveTextAsync("2шт");
        await Expect(Page.Locator(".costbar .cost b")).ToHaveTextAsync("30 грн"); // 2 × 150 грн / 10 шт
        await SavedRecipeAsync(recipe.Id, r => r.Items.SequenceEqual([new RecipeItemDto(luffa.Id, 2)]));
    }

    [Fact]
    public async Task When_picking_an_essential_oil_removes_the_fragrance_Then_the_notice_brings_it_back()
    {
        var fragrance = await Api.SaveAsync(Fragrance(name: Unique("Запашка")));
        var oil = await Api.SaveAsync(EssentialOil(Unique("Мʼята")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Aроматні"), new RecipeItemDto(fragrance.Id, 5)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Ефірна олія" }).ClickAsync();
        await Dialog("Ефірна олія").Locator(".pf-item", new() { HasText = oil.Name }).ClickAsync();

        await Expect(Toast("Запашки прибрано")).ToBeVisibleAsync();
        await Expect(Item(fragrance.Name)).ToHaveCountAsync(0);

        await Toast("Запашки прибрано").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await Expect(Item(oil.Name)).ToHaveCountAsync(0);
        await Expect(Item(fragrance.Name)).ToHaveCountAsync(1);
        await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 1 && r.Items[0].IngredientId == fragrance.Id);
    }

    [Fact]
    public async Task When_the_recipe_is_left_Then_its_undo_toasts_go_away()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Умбра")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Піти"), new RecipeItemDto(pigment.Id, 2)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Прибрати" }).ClickAsync();
        await Expect(Toast("Прибрано")).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Toast("Прибрано")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_on_a_tablet_Then_the_stepper_buttons_are_48px_and_remove_is_44px()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Бузок")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Планшет"), new RecipeItemDto(pigment.Id, 2)));
        await Page.SetViewportSizeAsync(800, 1280);
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        foreach (var name in new[] { "Менше", "Більше" })
        {
            var box = (await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = name }).BoundingBoxAsync())!;
            Assert.True(box.Width >= 48 && box.Height >= 48, $"«{name}» is {box.Width}×{box.Height}.");
        }
        var remove = (await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Прибрати" }).BoundingBoxAsync())!;
        Assert.True(remove.Width >= 44 && remove.Height >= 44, $"«Прибрати» is {remove.Width}×{remove.Height}.");
    }

    private async Task<(IngredientDto Base, RecipeDto Recipe)> OpenWithBaseAsync(decimal amount)
    {
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Кроки"), new RecipeItemDto(soapBase.Id, amount)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        return (soapBase, recipe);
    }

    [Theory]
    [InlineData(49, "Більше", "50")]
    [InlineData(50, "Більше", "55")]
    [InlineData(50, "Менше", "49")]
    [InlineData(20, "Менше", "19")]
    [InlineData(200, "Більше", "210")]
    [InlineData(5, "Більше", "5,5")]
    public async Task When_the_stepper_is_used_on_grams_Then_the_step_follows_the_value(int start, string button, string expected)
    {
        var (soapBase, _) = await OpenWithBaseAsync(start);

        await Item(soapBase.Name).GetByRole(AriaRole.Button, new() { Name = button }).ClickAsync();

        await Expect(Item(soapBase.Name).GetByLabel($"Кількість: {soapBase.Name}")).ToContainTextAsync(expected);
    }

    [Fact]
    public async Task When_the_amount_is_at_its_minimum_Then_minus_keeps_it_and_never_removes_the_item()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Мінімум")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Мінімум"), new RecipeItemDto(pigment.Id, 1)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Менше" }).ClickAsync();

        await Expect(Item(pigment.Name).GetByLabel($"Кількість: {pigment.Name}")).ToContainTextAsync("1");
        await Expect(Item(pigment.Name)).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task When_the_amount_is_tapped_Then_the_panel_steps_offers_quick_amounts_and_takes_a_typed_value()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Лаванда"), typicalDrops: 10) with { PhotoUrl = "/icon-192.png" });
        await Api.SaveAsync(Recipe(Unique("Інший"), new RecipeItemDto(pigment.Id, 6)));
        await Api.SaveAsync(Recipe(Unique("Ще інший"), new RecipeItemDto(pigment.Id, 15)));
        var recipe = await Api.SaveAsync(Recipe(Unique("Панель"), new RecipeItemDto(pigment.Id, 12)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Item(pigment.Name).GetByLabel($"Кількість: {pigment.Name}").ClickAsync();
        var panel = Dialog($"Кількість: {pigment.Name}");
        await Expect(panel).ToContainTextAsync(pigment.Name);
        await Expect(panel.Locator(".amount-photo img")).ToHaveAttributeAsync("src", "/icon-192.png");
        await Expect(panel.GetByLabel("Кількість", new() { Exact = true })).ToHaveValueAsync("12");

        await panel.GetByRole(AriaRole.Button, new() { Name = "+5" }).ClickAsync();
        await panel.GetByRole(AriaRole.Button, new() { Name = "−1" }).ClickAsync();
        await Expect(panel.GetByLabel("Кількість", new() { Exact = true })).ToHaveValueAsync("16");

        var chips = panel.Locator(".amount-presets .chip");
        await Expect(chips).ToHaveTextAsync(["6", "10", "15"]);
        await chips.Nth(2).ClickAsync();
        await Expect(panel.GetByLabel("Кількість", new() { Exact = true })).ToHaveValueAsync("15");

        await panel.GetByLabel("Кількість", new() { Exact = true }).FillAsync("0");
        await panel.GetByLabel("Кількість", new() { Exact = true }).PressAsync("Tab");
        await Expect(panel.GetByLabel("Кількість", new() { Exact = true })).ToHaveValueAsync("1");
        await panel.GetByLabel("Кількість", new() { Exact = true }).FillAsync("9");
        await panel.GetByLabel("Кількість", new() { Exact = true }).PressAsync("Enter");

        await Expect(panel).ToHaveCountAsync(0);
        await Expect(Item(pigment.Name).GetByLabel($"Кількість: {pigment.Name}")).ToContainTextAsync("9");
        await SavedRecipeAsync(recipe.Id, r => r.Items.Single().Amount == 9);
    }

    [Fact]
    public async Task When_on_a_phone_Then_an_item_is_two_lines_with_48px_steppers_and_remove_in_the_photo_corner()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Дві лінії")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Телефон"), new RecipeItemDto(pigment.Id, 5)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        var item = (await Item(pigment.Name).BoundingBoxAsync())!;
        var photo = (await Item(pigment.Name).Locator(".tile-photo").BoundingBoxAsync())!;
        var stepper = (await Item(pigment.Name).Locator(".stepper").BoundingBoxAsync())!;
        var remove = (await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Прибрати" }).BoundingBoxAsync())!;
        var plus = (await Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = "Більше" }).BoundingBoxAsync())!;

        Assert.Equal(56, photo.Width);
        Assert.True(plus.Width >= 48 && plus.Height >= 48, $"«Більше» is {plus.Width}×{plus.Height}.");
        Assert.True(stepper.Y >= item.Y + 40, "The stepper sits under the name.");
        Assert.True(item.Height > 80 && item.Height < 120, $"A row is {item.Height} px tall.");
        var (cx, cy) = (remove.X + remove.Width / 2, remove.Y + remove.Height / 2);
        Assert.True(Math.Abs(cx - (photo.X + photo.Width)) <= 16 && Math.Abs(cy - photo.Y) <= 16, "«×» sits in the photo corner.");
        Assert.True(remove.Y + remove.Height <= plus.Y, "«×» is on another line than «+».");
    }

    private async Task RecordBatchAsync(Guid recipeId, int pieces) =>
        (await Api.PutAsJsonAsync($"/api/recipes/{recipeId}/batches/{Guid.CreateVersion7()}", new BatchRequest(pieces))).EnsureSuccessStatusCode();

    [Fact]
    public async Task When_the_recipe_is_unknown_Then_a_way_back_is_shown()
    {
        await OpenAsync($"/soap/recipes/{Guid.CreateVersion7()}");

        await Expect(Page.GetByText("Рецепт не знайдено.")).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "До списку" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
    }

    private async Task<(IngredientDto Soapbase, RecipeDto Recipe, ILocator Panel)> OpenAmountPanelAsync(decimal amount)
    {
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Панель"), new RecipeItemDto(soapBase.Id, amount)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Item(soapBase.Name).GetByLabel($"Кількість: {soapBase.Name}").ClickAsync();
        var panel = Dialog($"Кількість: {soapBase.Name}");
        await Expect(panel).ToBeVisibleAsync();
        return (soapBase, recipe, panel);
    }

    [Fact]
    public async Task When_the_amount_panel_opens_on_a_phone_Then_it_is_styled_like_the_design()
    {
        var (_, _, panel) = await OpenAmountPanelAsync(100);

        foreach (var step in new[] { "−25", "−5", "+5", "+25" })
        {
            var button = panel.GetByRole(AriaRole.Button, new() { Name = step, Exact = true });
            var box = (await button.BoundingBoxAsync())!;
            Assert.True(box.Width >= 48 && box.Height >= 48, $"«{step}» is {box.Width}×{box.Height}.");
            await Expect(button).ToHaveCSSAsync("border-top-left-radius", "16px");
        }
        var value = panel.GetByLabel("Кількість", new() { Exact = true });
        Assert.True(await value.EvaluateAsync<double>("e => parseFloat(getComputedStyle(e).fontSize)") >= 30, "The value should be big.");
        Assert.Equal("center", await value.EvaluateAsync<string>("e => getComputedStyle(e).textAlign"));
        await Expect(value).ToHaveCSSAsync("border-top-width", "0px");
        var done = (await panel.GetByRole(AriaRole.Button, new() { Name = "Готово" }).BoundingBoxAsync())!;
        var sheet = (await panel.BoundingBoxAsync())!;
        Assert.True(done.Width > sheet.Width - 60, "«Готово» should span the panel.");
        Assert.True(done.X + done.Width <= sheet.X + sheet.Width + 1, "The panel must not overflow.");
    }

    [Fact]
    public async Task When_the_amount_is_at_a_range_boundary_Then_the_minus_buttons_are_labelled_with_the_step_they_take()
    {
        var (soapBase, recipe, panel) = await OpenAmountPanelAsync(50);

        // At 50 г «+» moves by 5, «−» by 1 (to 49).
        await Expect(panel.GetByRole(AriaRole.Button, new() { Name = "−1", Exact = true })).ToBeVisibleAsync();
        await Expect(panel.GetByRole(AriaRole.Button, new() { Name = "−5", Exact = true })).ToBeVisibleAsync();
        await Expect(panel.GetByRole(AriaRole.Button, new() { Name = "+5", Exact = true })).ToBeVisibleAsync();
        await panel.GetByRole(AriaRole.Button, new() { Name = "−1", Exact = true }).ClickAsync();
        await SavedRecipeAsync(recipe.Id, r => r.Items.Single(i => i.IngredientId == soapBase.Id).Amount == 49);
    }

    [Fact]
    public async Task When_the_panel_field_is_cleared_Then_the_previous_amount_stays_and_a_zero_becomes_the_minimum()
    {
        var (_, _, panel) = await OpenAmountPanelAsync(40);
        var value = panel.GetByLabel("Кількість", new() { Exact = true });

        await value.FillAsync("");
        await value.PressAsync("Tab");
        await Expect(value).ToHaveValueAsync("40");

        await value.FillAsync("0");
        await value.PressAsync("Tab");
        await Expect(value).ToHaveValueAsync("0.1");
    }

    [Fact]
    public async Task When_an_amount_button_is_read_Then_its_name_carries_the_value_and_unit()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Лазур"), typicalDrops: 3));
        var recipe = await Api.SaveAsync(Recipe(Unique("Назва"), new RecipeItemDto(pigment.Id, 12)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        var button = Item(pigment.Name).GetByRole(AriaRole.Button, new() { Name = $"Кількість: {pigment.Name}, 12" });
        await Expect(button).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task When_a_picked_ingredient_is_unticked_in_the_picker_Then_the_toast_brings_it_back()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Сієна")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Зняти"), new RecipeItemDto(pigment.Id, 2)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Item(pigment.Name).Locator(".item-main").ClickAsync();
        var picker = Dialog("Барвник");

        await picker.Locator(".pf-item.on", new() { HasText = pigment.Name }).ClickAsync();

        await Expect(Toast($"Прибрано: {pigment.Name}")).ToBeVisibleAsync();
        await Expect(Item(pigment.Name)).ToHaveCountAsync(0);
        await Toast($"Прибрано: {pigment.Name}").GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();
        await Expect(Item(pigment.Name)).ToHaveCountAsync(1);
        await SavedRecipeAsync(recipe.Id, r => r.Items.Count == 1 && r.Items[0].Amount == 2);
    }

    [Fact]
    public async Task When_the_recipe_is_left_Then_the_automatic_notice_toasts_go_away_too()
    {
        var fragrance = await Api.SaveAsync(Fragrance(name: Unique("Запашка")));
        var oil = await Api.SaveAsync(EssentialOil(Unique("Лаванда")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Піти з нотатком"), new RecipeItemDto(fragrance.Id, 5)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Ефірна олія" }).ClickAsync();
        await Dialog("Ефірна олія").Locator(".pf-item", new() { HasText = oil.Name }).ClickAsync();
        await Expect(Toast("Запашки прибрано")).ToBeVisibleAsync();
        await Dialog("Ефірна олія").GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex("/soap$"));
        await Expect(Toast("Запашки прибрано")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_batch_is_undone_while_an_amount_edit_is_pending_Then_both_the_edit_and_the_restored_time_survive()
    {
        var soapBase = await Api.SaveAsync(SoapBase(Unique("Основа")));
        var pigment = await Api.SaveAsync(Pigment(Unique("Охра")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Злиття"), new RecipeItemDto(soapBase.Id, 100), new RecipeItemDto(pigment.Id, 2)) with { TimeMinutes = 30 });
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        var gate = new TaskCompletionSource();
        await Page.RouteAsync("**/api/recipes/*", async route =>
        {
            if (route.Request.Method == "PUT") await gate.Task;
            await route.ContinueAsync();
        });

        await Item(soapBase.Name).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        // While the save waits, the server copy changes elsewhere (what undoing a batch does): a newer version.
        var current = (await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{recipe.Id}"))!;
        await Api.SaveAsync(current with { TimeMinutes = 45 });
        gate.SetResult();

        var saved = await SavedRecipeAsync(recipe.Id, r => r.Items.Single(i => i.IngredientId == soapBase.Id).Amount > 100);
        Assert.Equal(45, saved.TimeMinutes);
        await Expect(Toast("змінили на іншому пристрої")).ToHaveCountAsync(0);
        await Expect(Page.Locator(".metric").Nth(1).Locator(".metric-body > span")).ToHaveTextAsync("45 хв");
    }
}
