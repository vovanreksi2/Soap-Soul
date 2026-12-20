using System.Net.Http.Json;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>A fragrance belongs to soap and perfume together: one copy in the app, whichever line it is made or edited in.</summary>
public class SharedIngredientTests(AppFixture app) : UiTest(app)
{
    /// <summary>Goes to another screen without reloading the page, so the app keeps what it has loaded.</summary>
    private async Task GoAsync(string url)
    {
        await Page.EvaluateAsync("url => Blazor.navigateTo(url)", url);
        await Expect(Page.Locator(".screen")).ToBeVisibleAsync();
    }

    /// <summary>An empty soap recipe shows its fragrance as an empty slot (fragrance or essential oil is a «one of» group); perfume's is a required slot.</summary>
    private async Task<ILocator> OpenFragrancePickerAsync(string slot)
    {
        await Page.Locator(slot, new() { HasText = "Запашка" }).ClickAsync();
        return Dialog("Запашка");
    }

    [Fact]
    public async Task When_a_fragrance_is_made_in_soap_Then_perfume_offers_it_without_a_reload_and_edits_and_stock_stay_one_copy()
    {
        var soap = await Api.SaveAsync(Recipe(Unique("Мило"), []) with { Weight = 0 });
        var perfume = await Api.SaveAsync(Recipe(SoapAndSoul.Domain.Catalog.CosmeticLine.Perfume, Unique("Парфум")) with { Weight = 0 });
        var name = Unique("Спільна запашка");
        await Page.SetViewportSizeAsync(390, 844);

        // Perfume is loaded first, so the new fragrance has to reach its list from the soap screen.
        await OpenAsync($"/perfume/recipes/{perfume.Id}");
        await GoAsync($"/soap/recipes/{soap.Id}");
        var picker = await OpenFragrancePickerAsync(".slot-empty");
        await picker.GetByRole(AriaRole.Button, new() { Name = "Новий інгредієнт" }).ClickAsync();
        var form = Dialog("Новий інгредієнт · Запашка");
        await form.GetByLabel("Назва").FillAsync(name);
        await form.GetByLabel("Порція на 1 шт").FillAsync("10");
        await form.GetByLabel("Кількість", new() { Exact = true }).FillAsync("10");
        await form.GetByLabel("Ціна").FillAsync("150");
        await form.GetByRole(AriaRole.Button, new() { Name = "Додати", Exact = true }).ClickAsync();
        await Expect(form).ToHaveCountAsync(0);
        await picker.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        await GoAsync($"/perfume/recipes/{perfume.Id}");
        picker = await OpenFragrancePickerAsync(".slot-empty");
        var search = picker.GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(name);
        var card = picker.Locator(".pf-item", new() { HasText = name });
        await Expect(card).ToBeVisibleAsync();

        // Edit it from perfume ...
        var renamed = name + " нова";
        await card.GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        var edit = Dialog("· Запашка");
        await edit.GetByLabel("Назва").FillAsync(renamed);
        await edit.GetByRole(AriaRole.Button, new() { Name = "Зберегти" }).ClickAsync();
        await Expect(edit).ToHaveCountAsync(0);
        await picker.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

        // ... then take it out of stock from soap: the app holds the saved version, so there is no conflict.
        await GoAsync($"/soap/recipes/{soap.Id}");
        picker = await OpenFragrancePickerAsync(".item-main");
        search = picker.GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(renamed);
        var soapCard = picker.Locator(".pf-item", new() { HasText = renamed });
        await Expect(soapCard).ToBeVisibleAsync();
        await soapCard.GetByRole(AriaRole.Button, new() { Name = "Закінчилось", Exact = true }).ClickAsync();
        await Expect(soapCard).ToHaveAttributeAsync("data-state", "toorder");

        await WaitAsync(async () => (await Api.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Perfume"))!
            .Any(i => i.Name == renamed && !i.InStock), "The fragrance was not saved with the new name and out of stock.");
    }

    [Fact]
    public async Task When_gloves_are_made_for_soap_Then_the_perfume_and_candle_consumables_slot_offers_them_in_pairs()
    {
        var name = Unique("Рукавички");
        await Api.SaveAsync(new IngredientDto(Guid.CreateVersion7(), SoapAndSoul.Domain.Catalog.CategoryKey.Tools, name,
            SoapAndSoul.Domain.Catalog.MeasureUnit.Pair, 2, Packs(100, 250), null, 1, null));
        await Page.SetViewportSizeAsync(390, 844);

        foreach (var line in new[] { SoapAndSoul.Domain.Catalog.CosmeticLine.Perfume, SoapAndSoul.Domain.Catalog.CosmeticLine.Candle })
        {
            var recipe = await Api.SaveAsync(Recipe(line, Unique("Рецепт")) with { Weight = 0 });
            await OpenAsync($"/{(line == SoapAndSoul.Domain.Catalog.CosmeticLine.Perfume ? "perfume" : "candle")}/recipes/{recipe.Id}");
            await Page.Locator(".extra:not(.chip-add)", new() { HasText = "Витратні матеріали" }).ClickAsync();
            var picker = Dialog("Витратні матеріали");
            var search = picker.GetByPlaceholder("Пошук");
            if (await search.CountAsync() > 0) await search.FillAsync(name);
            var card = picker.Locator(".pf-item", new() { HasText = name });
            await Expect(card).ToBeVisibleAsync();
            await card.ClickAsync();
            await picker.GetByRole(AriaRole.Button, new() { Name = "Готово" }).ClickAsync();

            await Expect(Page.Locator(".item", new() { HasText = name })).ToBeVisibleAsync();
            await Expect(Page.GetByLabel($"Кількість: {name}").First).ToBeVisibleAsync();
            await Expect(Page.Locator(".item", new() { HasText = name })).ToContainTextAsync("на партію");
            await Expect(Page.Locator(".item", new() { HasText = name }).Locator(".unit")).ToHaveTextAsync("пар");
        }
    }
}
