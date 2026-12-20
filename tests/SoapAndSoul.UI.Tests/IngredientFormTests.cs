using System.Net.Http.Json;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>The ingredient form: photo first, camera and gallery on the photo, a cross to clear it.</summary>
public class IngredientFormTests(AppFixture app) : UiTest(app)
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private async Task<ILocator> OpenFormAsync(IngredientDto? existing = null, int width = 390, int height = 844)
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Форма"), existing is null ? [] : [new(existing.Id, 3)]) with { Weight = 0 });
        await Page.SetViewportSizeAsync(width, height);
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        if (existing is null)
        {
            await Page.Locator(".slot-empty", new() { HasText = "Барвник" }).ClickAsync();
            await Dialog("Барвник").GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
            return Dialog("Новий інгредієнт · Барвник");
        }
        await Page.Locator(".slots .item", new() { HasText = existing.Name }).Locator(".item-main").ClickAsync();
        // The shared database holds many colours by now: search, or the pigment may be past the first page of the picker.
        var search = Dialog("Барвник").GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(existing.Name);
        await Dialog("Барвник").Locator(".pf-item", new() { HasText = existing.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        return Dialog("· Барвник");
    }

    private async Task<string?> PhotoOfAsync(Guid id) =>
        (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == id).PhotoUrl;

    [Fact]
    public async Task When_the_category_has_a_colour_Then_the_palette_shows_and_for_a_mold_it_does_not()
    {
        var form = await OpenFormAsync();

        var swatches = form.Locator(".swatches .swatch");
        await Expect(form.GetByText("Колір на картинці")).ToBeVisibleAsync();
        await Expect(swatches).ToHaveCountAsync(13);
        await Expect(swatches.First).ToHaveAttributeAsync("aria-label", "Без кольору");
        await Expect(swatches.First).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Бузковий" })).ToHaveAttributeAsync("aria-pressed", "false");
        foreach (var swatch in await swatches.AllAsync())
        {
            var box = (await swatch.BoundingBoxAsync())!;
            Assert.True(box.Width >= 44 && box.Height >= 44, $"A swatch is {box.Width}×{box.Height}.");
        }

        var recipe = await Api.SaveAsync(Recipe(Unique("Без форми")) with { Weight = 0 });
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".slot-empty", new() { HasText = "Форма" }).ClickAsync();
        await Dialog("Форма").GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var mold = Dialog("Новий інгредієнт · Форма");
        await Expect(mold.GetByLabel("Назва")).ToBeVisibleAsync();
        await Expect(mold.GetByText("Колір на картинці")).ToHaveCountAsync(0);
        await Expect(mold.Locator(".swatches")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_swatch_is_chosen_Then_the_colour_is_saved_and_selected_when_the_form_is_reopened()
    {
        var form = await OpenFormAsync();
        var name = Unique("Бузкова");

        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("5");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("90");
        var lilac = form.GetByRole(AriaRole.Button, new() { Name = "Бузковий" });
        await lilac.ClickAsync();
        await Expect(lilac).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Без кольору" })).ToHaveAttributeAsync("aria-pressed", "false");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        var saved = (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Name == name);
        Assert.Equal("#B49BE6", saved.Color);
        var again = await OpenFormAsync(saved);
        await Expect(again.GetByRole(AriaRole.Button, new() { Name = "Бузковий" })).ToHaveAttributeAsync("aria-pressed", "true");

        await again.GetByRole(AriaRole.Button, new() { Name = "Без кольору" }).ClickAsync();
        await again.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(again).ToHaveCountAsync(0);
        Assert.Null((await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == saved.Id).Color);
    }

    [Fact]
    public async Task When_the_saved_colour_is_not_in_the_palette_Then_it_shows_as_one_more_selected_swatch()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Свій")) with { Color = "#123456" });

        var form = await OpenFormAsync(pigment, width: 1280, height: 800);

        var own = form.GetByRole(AriaRole.Button, new() { Name = "Свій колір" });
        await Expect(own).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(own.Locator(".dot")).ToHaveCSSAsync("background-color", "rgb(18, 52, 86)");
        await Expect(form.Locator(".swatches .swatch[aria-pressed=true]")).ToHaveCountAsync(1);
        await Expect(form.Locator(".swatches .swatch")).ToHaveCountAsync(14);
    }

    [Fact]
    public async Task When_another_swatch_is_picked_Then_the_custom_colour_stays_and_can_be_chosen_again()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Свій назад")) with { Color = "#123456" });
        var form = await OpenFormAsync(pigment);

        await form.GetByRole(AriaRole.Button, new() { Name = "Рожевий" }).ClickAsync();
        var own = form.GetByRole(AriaRole.Button, new() { Name = "Свій колір" });
        await Expect(own).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Рожевий" })).ToHaveAttributeAsync("aria-pressed", "true");

        await own.ClickAsync();
        await Expect(own).ToHaveAttributeAsync("aria-pressed", "true");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        Assert.Equal("#123456", (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == pigment.Id).Color);
    }

    [Fact]
    public async Task When_the_form_opens_Then_the_photo_comes_first_with_camera_and_gallery_inputs()
    {
        var form = await OpenFormAsync();

        await Expect(form.Locator(".form-photo .label span")).ToHaveTextAsync("Сфотографуйте інгредієнт");
        await Expect(form.Locator(".form-photo .label small")).ToHaveTextAsync("Фото стане обкладинкою у виборі");
        var camera = form.Locator("input[capture]");
        await Expect(camera).ToHaveAttributeAsync("capture", "environment");
        var id = await camera.GetAttributeAsync("id");
        await Expect(form.GetByText("Камера")).ToHaveAttributeAsync("for", id!);
        await Expect(form.GetByText("Галерея")).ToBeVisibleAsync();
        var photo = (await form.Locator(".form-photo").BoundingBoxAsync())!;
        var name = (await form.GetByLabel("Назва").BoundingBoxAsync())!;
        Assert.True(photo.Y < name.Y, "The photo is the first field.");
        Assert.True(Math.Abs(photo.Width / photo.Height - 2) < 0.05, $"The phone photo is {photo.Width}×{photo.Height}, not 2:1.");
    }

    [Fact]
    public async Task When_on_a_tablet_Then_the_photo_is_a_square_column_beside_the_fields()
    {
        var form = await OpenFormAsync(width: 800, height: 1280);

        // Sizes from the layout, not the box: the dialog is still scaling in.
        var size = await form.Locator(".form-photo").EvaluateAsync<double[]>("e => [e.offsetWidth, e.offsetHeight]");
        var photo = (await form.Locator(".form-photo").BoundingBoxAsync())!;
        var name = (await form.GetByLabel("Назва").BoundingBoxAsync())!;
        Assert.Equal(240, size[0]);
        Assert.Equal(size[0], size[1]);
        Assert.True(name.X > photo.X + photo.Width, "The fields are to the right of the photo.");
    }

    [Fact]
    public async Task When_a_photo_is_chosen_Then_it_is_shown_and_saved()
    {
        var form = await OpenFormAsync();
        var name = Unique("З фото");

        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("5");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("90");
        await form.Locator("input[accept^='image/p']").SetInputFilesAsync(new FilePayload { Name = "a.png", MimeType = "image/png", Buffer = Png });
        await Expect(form.Locator(".form-photo img")).ToHaveAttributeAsync("src", new System.Text.RegularExpressions.Regex("^/images/"));
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        var saved = (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Name == name);
        Assert.StartsWith("/images/", saved.PhotoUrl);
    }

    [Fact]
    public async Task When_the_cross_is_tapped_Then_the_photo_is_cleared_and_saved_without_it()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Знімок")) with { PhotoUrl = "/icon-192.png" });
        var form = await OpenFormAsync(pigment);

        var cross = form.GetByRole(AriaRole.Button, new() { Name = "Прибрати фото" });
        var box = (await cross.BoundingBoxAsync())!;
        Assert.True(box.Width >= 44 && box.Height >= 44, $"The cross is {box.Width}×{box.Height}.");
        await cross.ClickAsync();
        await Expect(form.Locator(".form-photo img")).ToHaveCountAsync(0);
        await Expect(form.Locator(".form-photo .label")).ToBeVisibleAsync();
        Assert.Equal("/icon-192.png", await PhotoOfAsync(pigment.Id));

        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        Assert.Null(await PhotoOfAsync(pigment.Id));
    }

    [Fact]
    public async Task When_a_photo_is_replaced_Then_the_spinner_covers_the_old_photo_until_the_upload_ends()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Заміна")) with { PhotoUrl = "/icon-192.png" });
        var form = await OpenFormAsync(pigment);
        var release = new TaskCompletionSource();
        await Page.RouteAsync("**/api/images", async route =>
        {
            await release.Task;
            await route.ContinueAsync();
        });

        await form.Locator("input[accept^='image/p']").SetInputFilesAsync(new FilePayload { Name = "a.png", MimeType = "image/png", Buffer = Png });
        await Expect(form.Locator(".form-photo .busy .spinner")).ToBeVisibleAsync();
        await Expect(form.Locator(".form-photo img")).ToHaveAttributeAsync("src", "/icon-192.png");
        release.SetResult();
        await Expect(form.Locator(".form-photo .busy")).ToHaveCountAsync(0);
        await Expect(form.Locator(".form-photo img")).ToHaveAttributeAsync("src", new System.Text.RegularExpressions.Regex("^/images/"));
    }

    [Fact]
    public async Task When_shift_tabbing_back_from_the_name_Then_the_gallery_input_gets_focus_and_enter_or_space_opens_the_file_chooser()
    {
        // Playwright only reports a file chooser once its interception is on, which a listener switches on asynchronously.
        // Listen from the start, long before the keys are pressed, so a busy machine cannot open the real dialog first.
        var choosers = new System.Collections.Concurrent.ConcurrentQueue<IFileChooser>();
        Page.FileChooser += (_, chooser) => choosers.Enqueue(chooser);
        var form = await OpenFormAsync();
        var gallery = form.Locator("input[accept^='image/p']");

        // The gallery input is the last stop of the photo, right before the name field (the camera one is hidden with a mouse).
        await form.GetByLabel("Назва").FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Expect(gallery).ToBeFocusedAsync();
        var ring = await form.Locator("label.photo-act", new() { HasText = "Галерея" })
            .EvaluateAsync<string>("e => getComputedStyle(e).outlineStyle");
        Assert.Equal("solid", ring);

        await Page.Keyboard.PressAsync("Enter");
        await WaitAsync(() => Task.FromResult(choosers.Count == 1), "Enter did not open the file chooser.");
        Assert.True(choosers.TryDequeue(out var chooser));
        Assert.False(chooser.IsMultiple);
        await Page.Keyboard.PressAsync("Space");
        await WaitAsync(() => Task.FromResult(choosers.Count == 1), "Space did not open the file chooser.");
    }

    private static PackSourceDto Site(DateTimeOffset? at = null, bool gone = false) =>
        new("aromasoap.com.ua", "https://www.aromasoap.com.ua/ua/lavanda.html", at ?? DateTimeOffset.UtcNow.AddDays(-1), gone);

    private async Task<IngredientDto> SavedWithPacksAsync(string name, params PackDto[] packs) =>
        await Api.SaveAsync(Pigment(Unique(name)) with { Packs = packs });

    private async Task<IngredientDto> FromApiAsync(Guid id) =>
        (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == id);

    private static ILocator Tiles(ILocator form) => form.Locator(".packs .pack:not(.add)");

    [Fact]
    public async Task When_a_new_ingredient_is_opened_Then_it_has_one_empty_chosen_pack_with_its_editor_open_and_nothing_to_remove()
    {
        var form = await OpenFormAsync();

        await Expect(form.GetByText("Фасовка", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Tiles(form)).ToHaveCountAsync(1);
        await Expect(Tiles(form)).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Tiles(form)).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(form.GetByLabel("Кількість", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Прибрати фасовку" })).ToHaveCountAsync(0);
        await Expect(form.Locator(".hint-box")).ToContainTextAsync("Вкажіть фасовку");

        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("1290");
        await Expect(Tiles(form)).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("10 мл\\s*1.290 грн"));
        await Expect(form.Locator(".hint-box")).ToContainTextAsync("Ціна за крап");
    }

    [Fact]
    public async Task When_the_form_opens_Then_the_chosen_pack_is_open_and_another_tile_is_chosen_with_its_editor_open_and_tapping_the_chosen_one_closes_it()
    {
        var pigment = await SavedWithPacksAsync("Фасовки",
            new PackDto(Guid.CreateVersion7(), 10, 45, true), new PackDto(Guid.CreateVersion7(), 50, 165, false), new PackDto(Guid.CreateVersion7(), 100, 290, false));
        var form = await OpenFormAsync(pigment);
        var tiles = Tiles(form);

        await Expect(tiles).ToHaveCountAsync(3);
        await Expect(tiles.Nth(0)).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(tiles.Nth(0)).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(tiles.Nth(1)).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(tiles.Nth(1)).Not.ToHaveAttributeAsync("aria-expanded", new System.Text.RegularExpressions.Regex(".*"));
        await Expect(form.GetByLabel("Кількість", new() { Exact = true })).ToHaveValueAsync("10");
        await Expect(form.GetByLabel("Ціна")).ToHaveValueAsync("45");
        var hint = form.Locator(".hint-box");
        await Expect(hint).ToContainTextAsync("0,23"); // 45 грн / (10 мл × 20 крап)

        await tiles.Nth(1).ClickAsync();
        await Expect(tiles.Nth(1)).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(tiles.Nth(1)).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(tiles.Nth(0)).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(form.GetByLabel("Кількість", new() { Exact = true })).ToHaveValueAsync("50");
        await Expect(form.GetByLabel("Ціна")).ToHaveValueAsync("165");
        await Expect(hint).ToContainTextAsync("0,17"); // 165 / (50 × 20) = 0,165

        await tiles.Nth(1).ClickAsync();
        await Expect(tiles.Nth(1)).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(form.GetByLabel("Кількість", new() { Exact = true })).ToHaveCountAsync(0);
        await tiles.Nth(1).ClickAsync();
        await Expect(tiles.Nth(1)).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(form.GetByLabel("Кількість", new() { Exact = true })).ToHaveValueAsync("50");

        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        var saved = await FromApiAsync(pigment.Id);
        Assert.Equal(50, saved.ChosenPack()!.Quantity);
        Assert.Equal(3, saved.Packs.Count);
    }

    [Fact]
    public async Task When_the_form_has_packs_Then_the_add_tile_shows_the_caption_Додати()
    {
        var pigment = await SavedWithPacksAsync("Підпис додати",
            new PackDto(Guid.CreateVersion7(), 10, 45, true), new PackDto(Guid.CreateVersion7(), 50, 165, false));
        var form = await OpenFormAsync(pigment);

        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Додати фасовку" })).ToContainTextAsync("Додати");
    }

    [Fact]
    public async Task When_a_pack_is_added_edited_and_removed_Then_the_set_is_saved_with_the_chosen_one()
    {
        var pigment = await SavedWithPacksAsync("Додати фасовку",
            new PackDto(Guid.CreateVersion7(), 10, 45, true), new PackDto(Guid.CreateVersion7(), 50, 165, false));
        var form = await OpenFormAsync(pigment);
        var tiles = Tiles(form);

        await form.GetByRole(AriaRole.Button, new() { Name = "Додати фасовку" }).ClickAsync();
        await Expect(tiles).ToHaveCountAsync(3);
        await Expect(tiles.Nth(2)).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(tiles.Nth(2)).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" })).ToBeEnabledAsync(); // a blank pack is left out of the save
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("500");
        await form.GetByLabel("Ціна").FillAsync("1290");
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" })).ToBeEnabledAsync();

        await tiles.Nth(0).ClickAsync();
        await Expect(tiles.Nth(0)).ToHaveAttributeAsync("aria-expanded", "true");
        await form.GetByRole(AriaRole.Button, new() { Name = "Прибрати фасовку" }).ClickAsync();
        await Expect(tiles).ToHaveCountAsync(2);
        await Expect(tiles.Nth(1)).ToHaveAttributeAsync("aria-pressed", "true"); // the pack chosen before 10 мл (500 мл) is chosen again
        await Expect(form.GetByLabel("Кількість", new() { Exact = true })).ToHaveCountAsync(0);
        Assert.Equal(2, (await FromApiAsync(pigment.Id)).Packs.Count); // nothing is saved before «Зберегти»

        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        var saved = await FromApiAsync(pigment.Id);
        Assert.Equal([50m, 500m], saved.Packs.Select(p => p.Quantity));
        Assert.Equal(500, Assert.Single(saved.Packs, p => p.Chosen).Quantity);
    }

    [Fact]
    public async Task When_the_chosen_pack_is_removed_Then_the_pack_chosen_before_it_is_chosen_again()
    {
        var pigment = await SavedWithPacksAsync("Повернення вибору",
            new PackDto(Guid.CreateVersion7(), 10, 45, false), new PackDto(Guid.CreateVersion7(), 50, 165, true), new PackDto(Guid.CreateVersion7(), 100, 290, false));
        var form = await OpenFormAsync(pigment);
        var tiles = Tiles(form);

        await tiles.Nth(0).ClickAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Прибрати фасовку" }).ClickAsync();

        await Expect(tiles).ToHaveCountAsync(2);
        await Expect(tiles.Nth(0)).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(tiles.Nth(0)).ToContainTextAsync("50 мл");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        Assert.Equal(50, Assert.Single((await FromApiAsync(pigment.Id)).Packs, p => p.Chosen).Quantity);
    }

    [Fact]
    public async Task When_a_blank_pack_is_left_by_choosing_another_tile_Then_it_is_dropped_and_saving_stays_possible()
    {
        var pigment = await SavedWithPacksAsync("Порожня фасовка",
            new PackDto(Guid.CreateVersion7(), 10, 45, true), new PackDto(Guid.CreateVersion7(), 50, 165, false));
        var form = await OpenFormAsync(pigment);
        var tiles = Tiles(form);

        await form.GetByRole(AriaRole.Button, new() { Name = "Додати фасовку" }).ClickAsync();
        await Expect(tiles).ToHaveCountAsync(3);
        await tiles.Nth(1).ClickAsync();

        await Expect(tiles).ToHaveCountAsync(2);
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" })).ToBeEnabledAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        Assert.Equal([10m, 50m], (await FromApiAsync(pigment.Id)).Packs.Select(p => p.Quantity));
    }

    [Fact]
    public async Task When_a_new_pack_is_filled_and_its_editor_closes_Then_the_tiles_are_in_size_order()
    {
        var pigment = await SavedWithPacksAsync("Порядок плиток",
            new PackDto(Guid.CreateVersion7(), 10, 45, true), new PackDto(Guid.CreateVersion7(), 100, 290, false), new PackDto(Guid.CreateVersion7(), 500, 1290, false));
        var form = await OpenFormAsync(pigment);
        var tiles = Tiles(form);

        await form.GetByRole(AriaRole.Button, new() { Name = "Додати фасовку" }).ClickAsync();
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("200");
        await form.GetByLabel("Ціна").FillAsync("550");
        await Expect(tiles.Nth(3)).ToContainTextAsync("200 мл"); // not moved while typing

        await tiles.Nth(3).ClickAsync();

        await Expect(tiles.Nth(2)).ToContainTextAsync("200 мл");
        await Expect(tiles.Nth(2)).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(tiles.Nth(3)).ToContainTextAsync("500 мл");
    }

    [Fact]
    public async Task When_the_last_pack_is_left_Then_its_editor_is_open_and_it_cannot_be_removed()
    {
        var pigment = await SavedWithPacksAsync("Одна фасовка", new PackDto(Guid.CreateVersion7(), 10, 45, true));
        var form = await OpenFormAsync(pigment);

        await Expect(Tiles(form).First).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(form.GetByLabel("Кількість", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(form.GetByRole(AriaRole.Button, new() { Name = "Прибрати фасовку" })).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_the_chosen_pack_came_from_a_site_Then_a_grey_line_names_the_site_and_hides_when_the_price_is_edited()
    {
        var pigment = await SavedWithPacksAsync("З сайту",
            new PackDto(Guid.CreateVersion7(), 10, 45, true, Site()), new PackDto(Guid.CreateVersion7(), 50, 165, false));
        var form = await OpenFormAsync(pigment);
        var line = form.Locator(".pack-src");

        await Expect(line).ToContainTextAsync("aromasoap.com.ua · оновлено вчора");
        var link = line.GetByRole(AriaRole.Link, new() { Name = "aromasoap.com.ua" });
        await Expect(link).ToHaveAttributeAsync("href", "https://www.aromasoap.com.ua/ua/lavanda.html");
        await Expect(link).ToHaveAttributeAsync("target", "_blank");
        await Expect(link).ToHaveAttributeAsync("rel", "noopener");
        var refresh = line.GetByRole(AriaRole.Button, new() { Name = "Оновити ціни з сайту" });
        await Expect(refresh).ToHaveTextAsync("Оновити");
        var box = (await refresh.BoundingBoxAsync())!;
        Assert.True(box.Width >= 44 && box.Height >= 44, $"The refresh button is {box.Width}×{box.Height}.");

        await Tiles(form).Nth(1).ClickAsync(); // an own pack: no line
        await Expect(line).ToHaveCountAsync(0);
        await Tiles(form).Nth(0).ClickAsync();
        await Expect(line).ToBeVisibleAsync();

        await form.GetByLabel("Ціна").FillAsync("50");
        await Expect(line).ToHaveCountAsync(0);
        await form.GetByLabel("Ціна").FillAsync("45");
        await Expect(line).ToBeVisibleAsync();
        await form.GetByLabel("Ціна").FillAsync("50");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        Assert.Null((await FromApiAsync(pigment.Id)).Packs[0].Source);
    }

    [Fact]
    public async Task When_a_pack_is_no_longer_on_the_site_Then_the_grey_line_says_so()
    {
        var pigment = await SavedWithPacksAsync("Зникла", new PackDto(Guid.CreateVersion7(), 10, 45, true, Site(gone: true)));
        var form = await OpenFormAsync(pigment);

        await Expect(form.Locator(".pack-src")).ToContainTextAsync("aromasoap.com.ua · немає на сайті");
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(768, 1024)]
    [InlineData(1280, 800)]
    public async Task When_the_form_is_shown_at_any_width_Then_the_pack_tiles_are_three_columns_of_touch_targets(int width, int height)
    {
        var pigment = await SavedWithPacksAsync("Плитки",
            new PackDto(Guid.CreateVersion7(), 10, 45, true), new PackDto(Guid.CreateVersion7(), 30, 110, false), new PackDto(Guid.CreateVersion7(), 50, 165, false),
            new PackDto(Guid.CreateVersion7(), 100, 290, false), new PackDto(Guid.CreateVersion7(), 500, 1290, false));
        var form = await OpenFormAsync(pigment, width, height);

        // One measurement of everything, so a sheet that is still sliding in cannot skew it.
        var rects = await form.EvaluateAsync<double[][]>(
            "f => [f, ...f.querySelectorAll('.packs .pack')].map(e => { const r = e.getBoundingClientRect(); return [r.x, r.y, r.width, r.height]; })");
        var dialog = rects[0];
        var xs = new List<double>();
        var ys = new List<double>();
        foreach (var box in rects.Skip(1))
        {
            Assert.True(box[2] >= 44 && box[3] >= 44, $"A pack tile is {box[2]}×{box[3]}.");
            Assert.True(box[0] >= dialog[0] && box[0] + box[2] <= dialog[0] + dialog[2], "A tile sticks out of the form.");
            xs.Add(Math.Round(box[0]));
            ys.Add(Math.Round(box[1]));
        }
        Assert.Equal(6, xs.Count); // five packs and «+»
        Assert.Equal(3, xs.Distinct().Count());
        Assert.Equal(2, ys.Distinct().Count());
        Assert.False(await Page.EvaluateAsync<bool>("document.documentElement.scrollWidth > document.documentElement.clientWidth"));
    }

    [Fact]
    public async Task When_a_consumable_is_made_Then_the_unit_can_be_pairs_and_the_portion_is_per_batch()
    {
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Парфум")) with { Weight = 0 });
        var name = Unique("Рукавички");
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/perfume/recipes/{recipe.Id}");

        await Page.Locator(".extra:not(.chip-add)", new() { HasText = "Витратні матеріали" }).ClickAsync();
        await Dialog("Витратні матеріали").GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Витратні матеріали");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.Locator(".units .seg-btn", new() { HasText = "пар" }).ClickAsync();
        await form.GetByLabel("Порція на партію").FillAsync("2");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("100");
        await form.GetByLabel("Ціна").FillAsync("250");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        await WaitAsync(async () => (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Perfume"))!
            .Any(i => i.Name == name && i.Unit == SoapAndSoul.Domain.Catalog.MeasureUnit.Pair && i.TypicalAmount == 2),
            "The consumable was not saved in pairs.");
    }

    [Fact]
    public async Task When_a_fragrance_is_made_Then_the_form_offers_drops_and_millilitres_and_saves_millilitres()
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Мило")) with { Weight = 0 });
        var name = Unique("Запашка в мл");
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/soap/recipes/{recipe.Id}");

        await Page.Locator(".slot-empty", new() { HasText = "Запашка" }).ClickAsync(); // an empty slot while no aroma is chosen
        await Dialog("Запашка").GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Запашка");
        var units = form.Locator(".units:not(.stock-seg) .seg-btn");
        await Expect(units).ToHaveTextAsync(["крап", "мл"]);
        await Expect(units.First).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bon\b")); // drops are the default
        await form.GetByLabel("Назва").FillAsync(name);
        await units.Filter(new() { HasText = "мл" }).ClickAsync();
        await form.GetByLabel("Порція на 1 шт").FillAsync("1.5");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("140");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        await WaitAsync(async () => (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Perfume"))!
            .Any(i => i.Name == name && i.Unit == MeasureUnit.Milliliter && i.TypicalAmount == 1.5m),
            "The fragrance was not saved in millilitres (or is not offered in perfume).");
    }

    private async Task<ILocator> OpenCandleSlotPickerAsync(string category)
    {
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка"), []) with { Weight = 0 });
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/candle/recipes/{recipe.Id}");
        await Page.Locator(".slot-empty, .extra", new() { HasText = category }).First.ClickAsync();
        return Dialog(category);
    }

    private async Task<ILocator> OpenCandleItemPickerAsync(IngredientDto inRecipe, string category)
    {
        var recipe = await Api.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка"), [new RecipeItemDto(inRecipe.Id, 5)]) with { Weight = 0 });
        await Page.SetViewportSizeAsync(390, 844);
        await OpenAsync($"/candle/recipes/{recipe.Id}");
        await Page.Locator(".slots .item", new() { HasText = inRecipe.Name }).Locator(".item-main").ClickAsync();
        var picker = Dialog(category);
        var search = picker.GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(inRecipe.Name);
        return picker;
    }

    [Fact]
    public async Task When_a_candle_fragrance_is_made_Then_the_form_has_no_portion_and_the_ingredient_is_saved_at_zero()
    {
        var name = Unique("Запашка свічки");
        var picker = await OpenCandleSlotPickerAsync("Запашка");
        await picker.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Запашка");

        await Expect(form.GetByLabel("Порція на 1 шт")).ToHaveCountAsync(0);
        await Expect(form.Locator("#ing-portion")).ToHaveCountAsync(0);
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("100");
        await form.GetByLabel("Ціна").FillAsync("90");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);

        await WaitAsync(async () => (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Candle"))!
            .Any(i => i.Name == name && i.TypicalAmount == 0), "The candle fragrance was not saved at zero.");
    }

    [Fact]
    public async Task When_a_candle_ingredient_with_a_stored_portion_is_opened_and_closed_Then_nothing_is_asked_and_the_portion_is_kept()
    {
        var scent = await Api.SaveAsync(CandleItem(CategoryKey.CandleFragrance, Unique("Запашка"), MeasureUnit.Gram, 14));
        var picker = await OpenCandleItemPickerAsync(scent, "Запашка");
        await picker.Locator(".pf-item", new() { HasText = scent.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        var form = Dialog("· Запашка");
        await Expect(form).ToBeVisibleAsync();
        await Expect(form.Locator("#ing-portion")).ToHaveCountAsync(0);

        await Page.Keyboard.PressAsync("Escape");

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Dialog("Зберегти зміни?")).ToHaveCountAsync(0);
        var stored = (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Candle"))!.Single(i => i.Id == scent.Id);
        Assert.Equal(14, stored.TypicalAmount);
    }

    [Theory]
    [InlineData("Ємність")]
    [InlineData("Форма")]
    public async Task When_a_candle_vessel_is_made_Then_its_capacity_field_names_no_candle_weight(string category)
    {
        var picker = await OpenCandleSlotPickerAsync(category);
        await picker.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog($"Новий інгредієнт · {category}");

        await Expect(form.GetByLabel("Місткість (г)")).ToBeVisibleAsync();
        await Expect(form.GetByText("Вага свічки")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_candle_packaging_is_made_Then_the_form_still_has_the_portion()
    {
        var picker = await OpenCandleSlotPickerAsync("Пакування");
        await picker.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();

        await Expect(Dialog("Новий інгредієнт · Пакування").GetByLabel("Порція на 1 шт")).ToBeVisibleAsync();
    }
}
