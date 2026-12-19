using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Api.Sites;
using SoapAndSoul.Api.Tests;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>
/// «Ціни з сайтів»: «Оновити ціни» in the settings and «Оновити» in the grey line of an ingredient's pack. They run in their own app
/// (<see cref="RefreshUiTest"/>) against the fake site, because a full refresh adds products and marks packs all over the line.
/// </summary>
public class PriceRefreshTests(AppFixture app) : RefreshUiTest(app)
{
    private static readonly string Crystal = Url("soap-bases.html", "Основа для мила Crystal прозора"); // 500 г 180, 1 кг 330, 5 кг 1500
    private static readonly string Gold = Url("pigments.html", "Пігмент перламутровий золотий");        // 5 г 40, 10 г 70

    private static string Url(string file, string name) => AromasoapReader.ParseListing(FakeSite.Fixture(file)).Single(c => c.Name == name).Url;

    private static PackSourceDto Source(string url, int daysAgo = 5, bool gone = false) =>
        new(AromasoapReader.SiteName, url, DateTimeOffset.UtcNow.AddDays(-daysAgo), gone);

    /// <summary>A pigment sold in grams with its first pack from the site's golden pigment (5 г 40 грн today).</summary>
    private async Task<IngredientDto> GoldPigmentAsync(string name, decimal price = 35, params PackDto[] more) =>
        await Api.SaveAsync(Pigment(Unique(name)) with
        {
            Unit = MeasureUnit.Gram,
            Packs = [new PackDto(Guid.CreateVersion7(), 5, price, true, Source(Gold)), .. more],
        });

    private async Task<IngredientDto> FromApiAsync(Guid id) =>
        (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == id);

    private async Task<ILocator> OpenFormAsync(IngredientDto pigment)
    {
        var recipe = await Api.SaveAsync(Recipe(Unique("Фарбування"), [new(pigment.Id, 3)]) with { Weight = 0 });
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.Locator(".slots .item", new() { HasText = pigment.Name }).Locator(".item-main").ClickAsync();
        var search = Dialog("Барвник").GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(pigment.Name);
        await Dialog("Барвник").Locator(".pf-item", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        return Dialog("· Барвник");
    }

    private static ILocator Tiles(ILocator form) => form.Locator(".packs .pack:not(.add)");

    private static ILocator RefreshButton(ILocator form) => form.GetByRole(AriaRole.Button, new() { Name = "Оновити ціни з сайту" });

    private ILocator Undo(string toast) => Toast(toast).GetByRole(AriaRole.Button, new() { Name = "Повернути" });

    [Fact]
    public async Task When_prices_are_refreshed_in_the_settings_Then_one_toast_counts_them_and_undo_brings_everything_back()
    {
        var soapBase = await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.SoapBase, Unique("Основа"),
            MeasureUnit.Gram, 100, [new PackDto(Guid.CreateVersion7(), 1000, 300, true, Source(Crystal))], null, 1, null, false));
        var before = (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!;
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Налаштування" }).ClickAsync();
        var sheet = Dialog("Налаштування");

        await Expect(sheet.GetByText("Ціни з сайтів")).ToBeVisibleAsync();
        await Expect(sheet.Locator(".site")).ToHaveTextAsync(new Regex(@"aromasoap\.com\.ua\s*оновлено \d+ дн\. тому"));
        await sheet.GetByRole(AriaRole.Button, new() { Name = "Оновити ціни" }).ClickAsync();

        var toast = Page.Locator(".toast", new() { HasText = "Оновлено ціни: " });
        await Expect(toast).ToBeVisibleAsync();
        var changed = int.Parse(Regex.Match(await toast.InnerTextAsync(), @"Оновлено ціни: (\d+)").Groups[1].Value);
        Assert.True(changed > 1, "the linked base and the new products are counted");
        await Expect(sheet.Locator(".site")).ToContainTextAsync("оновлено сьогодні");
        Assert.Equal(330, (await FromApiAsync(soapBase.Id)).Packs.Single(p => p.Quantity == 1000).Price);
        var after = (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!;
        // What was counted: the ingredients that were there and changed (this base, and the ones other tests left linked) and the new products.
        var changedBefore = before.Count(b => after.Single(a => a.Id == b.Id).Version != b.Version);
        Assert.Equal(changedBefore + after.Count - before.Count, changed);
        Assert.Contains(after, i => i.Id == CatalogSeed.IdFor(Url("fragrances.html", "Лаванда запашка (ароматизатор)")));

        await toast.GetByRole(AriaRole.Button, new() { Name = "Повернути" }).ClickAsync();

        await WaitAsync(async () => (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Count == before.Count, "The new products were not removed.");
        var restored = await FromApiAsync(soapBase.Id);
        Assert.Equal([1000m], restored.Packs.Select(p => p.Quantity));
        Assert.Equal(300, restored.Packs.Single().Price);
    }

    [Fact]
    public async Task When_the_grey_line_is_refreshed_Then_the_open_form_takes_the_new_prices_and_saving_does_not_conflict()
    {
        var pigment = await GoldPigmentAsync("Золото");
        var form = await OpenFormAsync(pigment);
        await Expect(form.Locator(".pack-src")).ToContainTextAsync("оновлено 5 дн. тому");
        var box = (await RefreshButton(form).BoundingBoxAsync())!;
        Assert.True(box.Width >= 44 && box.Height >= 44, $"The refresh button is {box.Width}×{box.Height}.");

        await RefreshButton(form).ClickAsync();

        await Expect(Toast("Оновлено ціни: 1")).ToBeVisibleAsync();
        await Expect(Tiles(form)).ToHaveCountAsync(2);
        await Expect(Tiles(form).Nth(0)).ToContainTextAsync("40 грн");
        await Expect(Tiles(form).Nth(0)).ToHaveAttributeAsync("aria-pressed", "true"); // the chosen pack stays chosen
        await Expect(Tiles(form).Nth(1)).ToContainTextAsync("70 грн");
        await Expect(Tiles(form).Nth(1)).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(form.Locator(".pack-src")).ToContainTextAsync("оновлено сьогодні");

        await form.GetByLabel("Назва").FillAsync(pigment.Name + " нова");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast("Інгредієнт змінили на іншому пристрої")).ToHaveCountAsync(0);
        var saved = await FromApiAsync(pigment.Id);
        Assert.Equal(pigment.Name + " нова", saved.Name);
        Assert.Equal([40m, 70m], saved.Packs.Select(p => p.Price));
        Assert.Equal(5, Assert.Single(saved.Packs, p => p.Chosen).Quantity);
    }

    [Fact]
    public async Task When_the_pantry_is_the_first_screen_Then_refreshing_in_its_form_updates_the_row_and_saving_does_not_conflict()
    {
        var pigment = await GoldPigmentAsync("Золото комори");
        await OpenAsync("/pantry");
        await Page.GetByPlaceholder("Пошук за назвою").FillAsync(pigment.Name);
        await Page.GetByRole(AriaRole.Button, new() { Name = pigment.Name, Exact = true }).ClickAsync();
        var form = Dialog("· Барвник");

        await RefreshButton(form).ClickAsync();

        await Expect(Toast("Оновлено ціни: 1")).ToBeVisibleAsync();
        await Expect(Tiles(form)).ToHaveCountAsync(2);
        await Expect(Page.Locator(".pf-item", new() { HasText = pigment.Name }).Locator(".pf-meta")).ToContainTextAsync("5 г за 40 грн");
        await form.GetByLabel("Назва").FillAsync(pigment.Name + " нова");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast("Інгредієнт змінили на іншому пристрої")).ToHaveCountAsync(0);
        Assert.Equal(pigment.Name + " нова", (await FromApiAsync(pigment.Id)).Name);
    }

    [Fact]
    public async Task When_a_shown_row_moved_to_another_group_Then_a_refresh_from_its_form_updates_its_packs_and_saving_does_not_conflict()
    {
        var pigment = await GoldPigmentAsync("Золото групи");
        await OpenAsync("/pantry");
        await Page.GetByPlaceholder("Пошук за назвою").FillAsync(pigment.Name);
        var row = Page.Locator(".pf-item", new() { HasText = pigment.Name });
        await Expect(row).ToBeVisibleAsync();
        await row.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true }).ClickAsync(); // now «Треба замовити», drawn where it was
        await Expect(row.GetByRole(AriaRole.Button, new() { Name = "Куплено", Exact = true })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = pigment.Name, Exact = true }).ClickAsync();
        var form = Dialog("· Барвник");

        await RefreshButton(form).ClickAsync();

        await Expect(Toast("Оновлено ціни: 1")).ToBeVisibleAsync();
        await Expect(Tiles(form)).ToHaveCountAsync(2);
        await Expect(row.Locator(".pf-meta")).ToContainTextAsync("5 г за 40 грн");
        await form.GetByLabel("Назва").FillAsync(pigment.Name + " нова");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast("Інгредієнт змінили на іншому пристрої")).ToHaveCountAsync(0);
        Assert.Equal(pigment.Name + " нова", (await FromApiAsync(pigment.Id)).Name);
    }

    [Fact]
    public async Task When_the_pantry_was_visited_Then_refreshing_in_the_form_of_the_recipe_screen_still_saves_without_a_conflict()
    {
        var pigment = await GoldPigmentAsync("Золото після комори");
        var recipe = await Api.SaveAsync(Recipe(Unique("Фарбування після комори"), [new(pigment.Id, 3)]) with { Weight = 0 });
        await OpenAsync("/soap");
        await Page.Locator(".list-foot").GetByRole(AriaRole.Link, new() { Name = "Комора" }).ClickAsync();
        await Page.GetByPlaceholder("Пошук за назвою").FillAsync(pigment.Name);
        await Expect(Page.Locator(".pf-item", new() { HasText = pigment.Name })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Рецепти" }).ClickAsync();
        await Page.Locator(".card-main", new() { HasText = recipe.Name }).ClickAsync();
        await Page.Locator(".slots .item", new() { HasText = pigment.Name }).Locator(".item-main").ClickAsync();
        var search = Dialog("Барвник").GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(pigment.Name);
        await Dialog("Барвник").Locator(".pf-item", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        var form = Dialog("· Барвник");

        await RefreshButton(form).ClickAsync();
        await Expect(Tiles(form)).ToHaveCountAsync(2);
        await form.GetByLabel("Назва").FillAsync(pigment.Name + " нова");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();

        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast("Інгредієнт змінили на іншому пристрої")).ToHaveCountAsync(0);
        Assert.Equal(pigment.Name + " нова", (await FromApiAsync(pigment.Id)).Name);
    }

    [Fact]
    public async Task When_a_refresh_is_undone_with_the_form_open_Then_the_tiles_go_back_and_saving_does_not_conflict()
    {
        var pigment = await GoldPigmentAsync("Повернення");
        var form = await OpenFormAsync(pigment);
        await RefreshButton(form).ClickAsync();
        await Expect(Tiles(form)).ToHaveCountAsync(2);

        await Undo("Оновлено ціни: 1").ClickAsync();

        await Expect(Tiles(form)).ToHaveCountAsync(1);
        await Expect(Tiles(form).Nth(0)).ToContainTextAsync("35 грн");
        await form.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        await Expect(Toast("Інгредієнт змінили на іншому пристрої")).ToHaveCountAsync(0);
        Assert.Equal(35, Assert.Single((await FromApiAsync(pigment.Id)).Packs).Price);
    }

    [Fact]
    public async Task When_a_pack_is_edited_Then_the_refresh_button_is_hidden_so_no_edit_is_lost()
    {
        var pigment = await GoldPigmentAsync("Власна", 40, new PackDto(Guid.CreateVersion7(), 50, 165, false));
        var form = await OpenFormAsync(pigment);
        await Expect(RefreshButton(form)).ToBeVisibleAsync();

        await Tiles(form).Nth(1).ClickAsync(); // the own pack, its editor open
        await form.GetByLabel("Ціна").FillAsync("170");
        await Tiles(form).Nth(0).ClickAsync(); // back to the site pack, whose grey line shows

        await Expect(form.Locator(".pack-src")).ToBeVisibleAsync();
        await Expect(RefreshButton(form)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_nothing_changed_on_the_site_Then_the_toast_says_so_and_offers_no_undo()
    {
        var pigment = await GoldPigmentAsync("Без змін", 40, new PackDto(Guid.CreateVersion7(), 10, 70, false, Source(Gold)));
        var form = await OpenFormAsync(pigment);

        await RefreshButton(form).ClickAsync();

        var toast = Toast("Ціни без змін");
        await Expect(toast).ToBeVisibleAsync();
        await Expect(toast.GetByRole(AriaRole.Button)).ToHaveCountAsync(0);
        await Expect(form.Locator(".pack-src")).ToContainTextAsync("оновлено сьогодні");
    }

    [Fact]
    public async Task When_the_site_cannot_be_read_Then_a_toast_names_it_and_nothing_changes()
    {
        var pigment = await GoldPigmentAsync("Сайт недоступний");
        Supplier.Down();
        await OpenAsync("/soap");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Налаштування" }).ClickAsync();

        await Dialog("Налаштування").GetByRole(AriaRole.Button, new() { Name = "Оновити ціни" }).ClickAsync();

        await Expect(Toast("Не вдалося оновити: aromasoap.com.ua")).ToBeVisibleAsync();
        await Expect(Page.Locator(".toast", new() { HasText = "Оновлено ціни" })).ToHaveCountAsync(0);
        Assert.Equal(35, (await FromApiAsync(pigment.Id)).Packs.Single().Price);
    }
}
