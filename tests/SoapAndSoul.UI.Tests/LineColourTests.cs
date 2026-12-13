using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>
/// Every screen and window of a line takes the line's accent ramp, gradient, look tokens and focus ring; the warning colour,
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
    public async Task When_a_line_screen_is_open_Then_the_focus_ring_follows_the_line_and_the_warning_colour_stays_the_root_one(CosmeticLine line, string page, string focusTarget)
    {
        await OpenPageAsync(page, line);

        Assert.Equal(await ColorAsync("body", "--color-warn"), await ColorAsync(".screen", "--color-warn"));
        var focus = await ColorAsync(".screen", "--focus");
        Assert.NotEqual(await ColorAsync("body", "--focus"), focus);
        Assert.Equal(await ColorAsync(".screen", "--color-accent-300"), focus);

        await Page.Locator(focusTarget).First.FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal(focus, await RenderedAsync("document.activeElement", "outlineColor"));
    }

    private async Task<int[]> RenderedAsync(string element, string property) => await Page.EvaluateAsync<int[]>(
        $$"""
        () => {
          const css = getComputedStyle({{element}}).{{property}};
          const c = document.createElement('canvas'); c.width = c.height = 1;
          const x = c.getContext('2d', { willReadFrequently: true });
          x.fillStyle = '#000'; x.fillStyle = css; x.fillRect(0, 0, 1, 1);
          return Array.from(x.getImageData(0, 0, 1, 1).data).slice(0, 3);
        }
        """);

    [Theory]
    [InlineData(CosmeticLine.Candle)]
    [InlineData(CosmeticLine.Soap)]
    [InlineData(CosmeticLine.Perfume)]
    public async Task When_a_text_field_is_focused_on_a_line_Then_its_frame_is_the_line_colour(CosmeticLine line)
    {
        var (ingredient, recipe) = await SeedAsync(line);
        var root = await ColorAsync("body", "--focus");
        await OpenAsync($"/{Slug(line)}");
        var expected = await ColorAsync(".screen", "--color-accent-300");
        Assert.NotEqual(root, expected);

        var search = Page.Locator(".search .input");
        await search.FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal(expected, await RenderedAsync("document.activeElement", "outlineColor"));

        await OpenAsync($"/{Slug(line)}/recipes/{recipe.Id}");
        await Page.Locator(".title-btn").ClickAsync();
        await Expect(Page.Locator(".title-input")).ToBeFocusedAsync();
        Assert.Equal(expected, await RenderedAsync("document.activeElement", "outlineColor"));
        await Page.Keyboard.PressAsync("Tab");

        await Page.Locator("textarea.desc").FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal(expected, await RenderedAsync("document.activeElement", "outlineColor"));

        await Page.Locator(".metric").First.ClickAsync();
        Assert.Equal(expected, await RenderedAsync("document.activeElement.closest('.metric')", "outlineColor"));
        await Page.Keyboard.PressAsync("Escape");

        var category = Categories.Get(line, ingredient.Category).Label;
        await Page.Locator(".slots .item", new() { HasText = ingredient.Name }).Locator(".item-main").ClickAsync();
        var picker = Dialog(category);
        var pickerSearch = picker.GetByPlaceholder("Пошук");
        if (await pickerSearch.CountAsync() > 0) await pickerSearch.FillAsync(ingredient.Name);
        await picker.Locator(".pick", new() { HasText = ingredient.Name }).GetByRole(AriaRole.Button, new() { Name = "Редагувати" }).ClickAsync();
        await Page.Locator("#ing-name").FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal(expected, await RenderedAsync("document.activeElement", "outlineColor"));
    }

    [Fact]
    public async Task When_the_settings_field_is_focused_Then_its_frame_stays_lavender()
    {
        await OpenAsync("/candle");
        var root = await ColorAsync("body", "--focus");
        await Page.Locator(".list-foot").GetByRole(AriaRole.Button, new() { Name = "Налаштування" }).ClickAsync();
        await Page.Locator("#hourly-rate").FocusAsync();
        await Page.Keyboard.PressAsync("Shift+Tab");
        await Page.Keyboard.PressAsync("Tab");
        Assert.Equal(root, await RenderedAsync("document.activeElement", "outlineColor"));
    }

    [Fact]
    public async Task When_the_three_lines_are_open_Then_their_surfaces_differ_and_text_stays_readable_on_them()
    {
        var starts = new List<int[]>();
        foreach (var line in Categories.Lines)
        {
            await OpenAsync($"/{line.Slug}");
            var from = await ColorAsync(".screen", "--lift-from");
            var to = await ColorAsync(".screen", "--lift-to");
            starts.Add(from);
            var text = await ColorAsync("body", "--color-text");
            var muted = await ColorAsync("body", "--color-neutral-400");
            foreach (var surface in new[] { from, to })
            {
                Assert.True(Contrast(text, surface) >= 4.5, $"{line.Slug}: text on the surface is {Contrast(text, surface):0.0}:1.");
                Assert.True(Contrast(muted, surface) >= 4.5, $"{line.Slug}: neutral-400 on the surface is {Contrast(muted, surface):0.0}:1.");
            }
        }
        Assert.Equal(starts.Count, starts.Select(c => string.Join(",", c)).Distinct().Count());
    }

    [Fact]
    public async Task When_the_three_lines_are_open_Then_the_rendered_card_backgrounds_differ_in_text_and_in_first_stop_colour()
    {
        var images = new List<string>();
        var firstStops = new List<int[]>();
        foreach (var line in Categories.Lines)
        {
            await OpenPageAsync("list", line.Line);
            await Expect(Page.Locator(".swipe-main").First).ToBeVisibleAsync();
            images.Add(await Page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('.swipe-main')).backgroundImage"));
            firstStops.Add(await Page.EvaluateAsync<int[]>(
                """
                () => {
                  const image = getComputedStyle(document.querySelector('.swipe-main')).backgroundImage;
                  const first = /(?:oklch|oklab|lch|lab|color|rgba?)\([^)]*\)/.exec(image)[0];
                  const c = document.createElement('canvas'); c.width = c.height = 1;
                  const x = c.getContext('2d', { willReadFrequently: true });
                  x.fillStyle = '#000'; x.fillStyle = first; x.fillRect(0, 0, 1, 1);
                  return Array.from(x.getImageData(0, 0, 1, 1).data).slice(0, 3);
                }
                """));
        }
        Assert.Equal(images.Count, images.Distinct().Count());
        for (var i = 0; i < firstStops.Count; i++)
            for (var j = i + 1; j < firstStops.Count; j++)
            {
                var d = Math.Sqrt(Enumerable.Range(0, 3).Sum(k => Math.Pow(firstStops[i][k] - firstStops[j][k], 2)));
                Assert.True(d >= 12, $"The card backgrounds of lines {i} and {j} start {d:0.0} apart in RGB, less than 12.");
            }
    }

    [Theory]
    [InlineData(390, CosmeticLine.Candle)]
    [InlineData(390, CosmeticLine.Perfume)]
    [InlineData(1280, CosmeticLine.Soap)]
    [InlineData(1280, CosmeticLine.Candle)]
    public async Task When_a_recipe_is_open_Then_the_metrics_are_at_least_48px_high_with_an_icon_in_the_line_colour(int width, CosmeticLine line)
    {
        await Page.SetViewportSizeAsync(width, 900);
        await OpenPageAsync("recipe", line);

        var metrics = Page.Locator(".metric");
        await Expect(metrics).ToHaveCountAsync(2);
        var lineColour = await ColorAsync(".screen", "--line-c");
        for (var i = 0; i < 2; i++)
        {
            var box = (await metrics.Nth(i).BoundingBoxAsync())!;
            Assert.True(box.Height >= 48, $"A metric is {box.Height}px high at {width}px.");
            Assert.Equal(lineColour, await RenderedAsync($"document.querySelectorAll('.metric > i')[{i}]", "color"));
        }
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
