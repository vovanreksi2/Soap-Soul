using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>
/// Every screen and window of a line takes the line's accent ramp, gradient and look tokens; the focus ring, the warning colour,
/// the brewing picture's own colours and the windows with no line stay as they are (docs/changes/line-colours-audit.md).
/// Colours are resolved by the browser (a 1×1 canvas) and the contrast is computed here.
/// </summary>
public class LineColourTests(AppFixture app) : UiTest(app)
{
    private const string Resolve = """
        ([sel, token]) => {
          const el = sel === 'body' ? document.body : document.querySelector(sel);
          const css = getComputedStyle(el).getPropertyValue(token).trim();
          const c = document.createElement('canvas'); c.width = c.height = 1;
          const x = c.getContext('2d', { willReadFrequently: true });
          x.fillStyle = '#000'; x.fillStyle = css; x.fillRect(0, 0, 1, 1);
          return Array.from(x.getImageData(0, 0, 1, 1).data).slice(0, 3);
        }
        """;

    private static readonly string[] Pages = ["list", "recipe", "brew"];

    private async Task<int[]> ColorAsync(string selector, string token) => await Page.EvaluateAsync<int[]>(Resolve, new[] { selector, token });

    private Task<string> TokenAsync(string selector, string token) => Page.EvaluateAsync<string>(
        "([sel, token]) => getComputedStyle(sel === 'body' ? document.body : document.querySelector(sel)).getPropertyValue(token).trim()",
        new[] { selector, token });

    private static double Luminance(int[] rgb)
    {
        static double Channel(int v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Channel(rgb[0]) + 0.7152 * Channel(rgb[1]) + 0.0722 * Channel(rgb[2]);
    }

    private static double Contrast(int[] a, int[] b)
    {
        var (hi, lo) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (hi + 0.05) / (lo + 0.05);
    }

    private static string Slug(CosmeticLine line) => Categories.Line(line).Slug;

    private async Task<(IngredientDto Ingredient, RecipeDto Recipe)> SeedAsync(CosmeticLine line)
    {
        var ingredient = await Api.SaveAsync(line switch
        {
            CosmeticLine.Candle => Wax(Unique("Віск")),
            CosmeticLine.Perfume => Fragrance(CosmeticLine.Perfume, Unique("Запашка")),
            _ => Pigment(Unique("Охра")),
        });
        var recipe = await Api.SaveAsync(Recipe(line, Unique("Колір лінії"), new RecipeItemDto(ingredient.Id, 3)));
        return (ingredient, recipe);
    }

    private async Task OpenPageAsync(string page, CosmeticLine line)
    {
        var (_, recipe) = await SeedAsync(line);
        await OpenAsync(page switch
        {
            "list" => $"/{Slug(line)}",
            "recipe" => $"/{Slug(line)}/recipes/{recipe.Id}",
            _ => $"/{Slug(line)}/recipes/{recipe.Id}/brew",
        });
    }

    [Theory]
    [InlineData(CosmeticLine.Candle, "list")]
    [InlineData(CosmeticLine.Candle, "recipe")]
    [InlineData(CosmeticLine.Candle, "brew")]
    [InlineData(CosmeticLine.Soap, "list")]
    [InlineData(CosmeticLine.Soap, "recipe")]
    [InlineData(CosmeticLine.Soap, "brew")]
    [InlineData(CosmeticLine.Perfume, "list")]
    [InlineData(CosmeticLine.Perfume, "recipe")]
    [InlineData(CosmeticLine.Perfume, "brew")]
    public async Task When_a_line_screen_is_open_Then_the_gradient_stops_and_the_accent_are_readable_in_the_line_hue(CosmeticLine line, string page)
    {
        await OpenPageAsync(page, line);

        var ground = await ColorAsync(".screen", "--color-bg");
        var first = await ColorAsync(".screen", "--color-accent-400");
        var second = await ColorAsync(".screen", "--color-rose");
        var accent = await ColorAsync(".screen", "--color-accent");
        var ghost = await ColorAsync(".screen", "--color-accent-300");
        Assert.True(Contrast(ground, first) >= 4.5, $"{line}/{page}: the button text on the first stop is {Contrast(ground, first):0.0}:1.");
        Assert.True(Contrast(ground, second) >= 4.5, $"{line}/{page}: the button text on the second stop is {Contrast(ground, second):0.0}:1.");
        Assert.True(Contrast(accent, ground) >= 3, $"{line}/{page}: the accent on the ground is {Contrast(accent, ground):0.0}:1.");
        Assert.True(Contrast(ghost, ground) >= 4.5, $"{line}/{page}: ghost-button text on the ground is {Contrast(ghost, ground):0.0}:1.");

        var root = await ColorAsync("body", "--color-accent");
        Assert.NotEqual(root, accent);
        Assert.Equal(await TokenAsync(".screen", "--line-hue"), Categories.Line(line).Hue.ToString());
    }

    [Fact]
    public async Task When_the_three_lines_are_open_Then_each_has_its_own_accent_that_differs_from_the_lavender()
    {
        var accents = new List<int[]>();
        foreach (var line in Categories.Lines)
        {
            await OpenAsync($"/{line.Slug}");
            accents.Add(await ColorAsync(".screen", "--color-accent"));
        }

        Assert.Equal(Categories.Lines.Count, accents.Select(a => string.Join(",", a)).Distinct().Count());
        var root = await ColorAsync("body", "--color-accent");
        Assert.DoesNotContain(accents, a => a.SequenceEqual(root));
    }

    [Fact]
    public async Task When_a_line_screen_is_open_on_a_wide_window_Then_no_lavender_glow_is_painted_behind_it()
    {
        await Page.SetViewportSizeAsync(640, 700);
        await OpenAsync("/candle");
        var backdrop = await Page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundImage");
        var app = await Page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('.app')).backgroundImage");
        Assert.Equal("none", backdrop);
        Assert.Equal("none", app);
    }

    [Fact]
    public async Task When_a_line_screen_is_open_Then_the_look_tokens_inside_it_differ_from_the_root_ones()
    {
        await OpenAsync("/soap");

        foreach (var token in new[] { "--grad", "--grad-soft", "--tint", "--edge", "--glow", "--rule-grad", "--surface-lift" })
        {
            var inside = await TokenAsync(".screen", token);
            var outside = await TokenAsync("body", token);
            Assert.NotEmpty(inside);
            Assert.NotEqual(outside, inside);
        }
        var primary = await Page.Locator(".screen .btn-primary").First.EvaluateAsync<string>("e => getComputedStyle(e).backgroundImage");
        Assert.Contains("oklch", primary, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(CosmeticLine.Candle, "list", ".screen .btn-primary")]
    [InlineData(CosmeticLine.Soap, "recipe", ".brew-cta")]
    [InlineData(CosmeticLine.Perfume, "brew", ".brew-foot .btn-primary")]
    public async Task When_a_line_screen_is_open_Then_the_focus_ring_and_the_warning_colour_stay_the_root_ones(CosmeticLine line, string page, string focusTarget)
    {
        await OpenPageAsync(page, line);

        foreach (var token in new[] { "--focus", "--color-warn" })
            Assert.Equal(await ColorAsync("body", token), await ColorAsync(".screen", token));

        await Page.Keyboard.PressAsync("Tab");
        await Page.Locator(focusTarget).First.FocusAsync();
        var ring = await Page.EvaluateAsync<string>("() => getComputedStyle(document.activeElement).outlineColor");
        var expected = await Page.EvaluateAsync<string>(
            "() => { const e = document.createElement('i'); e.style.color = getComputedStyle(document.body).getPropertyValue('--focus'); document.body.append(e); const c = getComputedStyle(e).color; e.remove(); return c; }");
        Assert.Equal(expected, ring);
    }

    [Theory]
    [InlineData(CosmeticLine.Candle)]
    [InlineData(CosmeticLine.Soap)]
    [InlineData(CosmeticLine.Perfume)]
    public async Task When_sheets_of_a_line_are_open_Then_each_carries_the_line_hue(CosmeticLine line)
    {
        var (ingredient, recipe) = await SeedAsync(line);
        var hue = Categories.Line(line).Hue.ToString();
        var category = Categories.Get(line, ingredient.Category).Label;
        // Headless Chromium crashes when the sheet starts real speech recognition: the sheet opens as «not supported» instead.
        await Page.AddInitScriptAsync("delete window.SpeechRecognition; delete window.webkitSpeechRecognition;");
        await Page.RouteAsync("**/api/features", route => route.FulfillAsync(new() { ContentType = "application/json", Body = "{\"voiceDrafts\":true}" }));
        await OpenAsync($"/{Slug(line)}/recipes/{recipe.Id}");

        async Task AssertCarriesAsync(ILocator sheet)
        {
            await Expect(sheet).ToBeVisibleAsync();
            await Expect(sheet).ToHaveClassAsync(new Regex("line-tone"));
            Assert.Equal(hue, await sheet.EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('--line-hue').trim()"));
        }

        var item = Page.Locator(".slots .item", new() { HasText = ingredient.Name });
        await item.GetByLabel($"Кількість: {ingredient.Name}").ClickAsync();
        await AssertCarriesAsync(Dialog($"Кількість: {ingredient.Name}"));
        await Page.Keyboard.PressAsync("Escape");

        await item.Locator(".item-main").ClickAsync();
        var picker = Dialog(category);
        await AssertCarriesAsync(picker);
        var search = picker.GetByPlaceholder("Пошук");
        if (await search.CountAsync() > 0) await search.FillAsync(ingredient.Name); // the search field appears only in a long list
        await picker.Locator(".pick", new() { HasText = ingredient.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        var form = Dialog($"{ingredient.Name} · {category}");
        await AssertCarriesAsync(form);

        await form.GetByLabel("Назва").FillAsync(ingredient.Name + " змінено");
        await Page.Keyboard.PressAsync("Escape");
        await AssertCarriesAsync(Dialog("Зберегти зміни?"));
        await Dialog("Зберегти зміни?").GetByRole(AriaRole.Button, new() { Name = "Не зберігати" }).ClickAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(picker).ToHaveCountAsync(0);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Дії з рецептом" }).ClickAsync();
        await AssertCarriesAsync(Dialog("Дії з рецептом"));
        await Page.Keyboard.PressAsync("Escape");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Продиктувати" }).ClickAsync();
        await AssertCarriesAsync(Dialog("Голосовий ввід"));
    }

    [Fact]
    public async Task When_the_shopping_and_settings_sheets_are_open_Then_they_have_no_line_and_stay_lavender()
    {
        await OpenAsync("/candle");
        var root = await ColorAsync("body", "--color-accent");

        foreach (var (button, label) in new[] { ("Налаштування", "Налаштування"), ("Купити", "Купити") })
        {
            await Page.Locator(".list-foot").GetByRole(AriaRole.Button, new() { Name = button }).ClickAsync();
            var sheet = Dialog(label);
            await Expect(sheet).ToBeVisibleAsync();
            await Expect(sheet).Not.ToHaveClassAsync(new Regex("line-tone"));
            Assert.Equal("", await sheet.EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('--line-hue').trim()"));
            Assert.Equal(root, await ColorAsync(".sheet", "--color-accent"));
            await Page.Keyboard.PressAsync("Escape");
            await Expect(sheet).ToHaveCountAsync(0);
        }
    }

    [Fact]
    public async Task When_the_brewing_page_of_two_lines_is_open_Then_the_pictures_default_colours_are_the_same_and_the_root_ones()
    {
        string[] tokens = ["--art-spark", "--art-wisp", "--art-tint-1", "--art-tint-2", "--art-petal-1", "--art-petal-2", "--art-bud"];
        var seen = new List<string[]>();
        foreach (var line in new[] { CosmeticLine.Soap, CosmeticLine.Candle })
        {
            await OpenPageAsync("brew", line);
            await Expect(Page.Locator(".brew-art")).ToBeVisibleAsync();
            var colours = new List<string>();
            foreach (var token in tokens) colours.Add(string.Join(",", await ColorAsync(".brew-art", token)));
            seen.Add([.. colours]);
        }

        Assert.Equal(seen[0], seen[1]);
        var pins = new[] { "--app-accent-100", "--app-rose", "--app-accent-400", "--app-rose", "--app-accent-600", "--app-accent-500", "--app-rose" };
        for (var i = 0; i < tokens.Length; i++)
            Assert.Equal(string.Join(",", await ColorAsync("body", pins[i])), seen[0][i]);
    }
}
