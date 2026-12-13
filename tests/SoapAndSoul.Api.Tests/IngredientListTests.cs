using System.Net;
using System.Net.Http.Json;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

/// <summary><c>GET /api/ingredients</c> with its optional parameters: what «Комора» asks for.</summary>
public class IngredientListTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    /// <summary>A search text no other test's names share (the search is typo-tolerant, so it is long).</summary>
    private static string Mark() => "т" + Guid.NewGuid().ToString("N")[..12];

    private sealed record Listed(List<IngredientDto> Items, int Total);

    private async Task<Listed> ListAsync(string query)
    {
        // Without a line the server wants a page: ask for the most.
        if (!query.Contains("line=") && !query.Contains("take=")) query += "&take=200";
        var response = await _http.GetAsync("/api/ingredients?" + query);
        response.EnsureSuccessStatusCode();
        return new((await response.Content.ReadFromJsonAsync<List<IngredientDto>>())!, int.Parse(response.Headers.GetValues("X-Total-Count").Single()));
    }

    private static string[] Names(Listed l) => [.. l.Items.Select(i => i.Name)];

    private async Task RecordBatchAsync(Guid recipeId) =>
        (await _http.PutAsJsonAsync($"/api/recipes/{recipeId}/batches/{Guid.CreateVersion7()}", new BatchRequest(6))).EnsureSuccessStatusCode();

    [Fact]
    public async Task When_the_line_is_omitted_Then_every_line_is_listed_and_a_line_narrows_it()
    {
        var mark = Mark();
        var wax = await _http.SaveAsync(Wax(mark + " віск"));
        var pigment = await _http.SaveAsync(Pigment(mark + " барвник"));
        var bottle = await _http.SaveAsync(Bottle(mark + " флакон"));
        var oil = await _http.SaveAsync(Fragrance(mark + " запашка"));

        var all = await ListAsync($"q={mark}");
        Assert.Equal(4, all.Total);
        Assert.Equal(new[] { wax.Id, pigment.Id, bottle.Id, oil.Id }.Order(), all.Items.Select(i => i.Id).Order());

        var soap = await ListAsync($"q={mark}&line=Soap");
        Assert.Equal(new[] { pigment.Id, oil.Id }.Order(), soap.Items.Select(i => i.Id).Order());
        var candle = await ListAsync($"q={mark}&line=Candle");
        Assert.Equal([wax.Id], candle.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task When_a_line_is_asked_alone_Then_the_old_list_comes_back_ordered_by_category_with_no_recipe_count()
    {
        var response = await _http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");

        Assert.All(response!, i => Assert.Null(i.RecipeCount));
        Assert.Equal(response!.Select(i => i.Category).OrderBy(c => c), response!.Select(i => i.Category));
    }

    [Fact]
    public async Task When_categories_are_given_Then_the_list_narrows_to_them_and_meets_the_line()
    {
        var mark = Mark();
        var pigment = await _http.SaveAsync(Pigment(mark + " а"));
        var mold = await _http.SaveAsync(Mold(mark + " б"));
        var oil = await _http.SaveAsync(EssentialOil(mark + " в"));

        var two = await ListAsync($"q={mark}&category=Pigment&category=Mold");
        Assert.Equal(new[] { pigment.Id, mold.Id }.Order(), two.Items.Select(i => i.Id).Order());
        Assert.Equal(2, two.Total);

        var lower = await ListAsync($"q={mark}&category=pigment");
        Assert.Equal([pigment.Id], lower.Items.Select(i => i.Id));

        var none = await ListAsync($"q={mark}&line=Candle&category=Pigment"); // a soap category in the candle line
        Assert.Empty(none.Items);
        Assert.Equal(0, none.Total);
        Assert.DoesNotContain(oil.Id, two.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task When_a_category_is_unknown_Then_the_answer_is_400_with_a_readable_message()
    {
        var response = await _http.GetAsync("/api/ingredients?category=Nonsense");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Невідома категорія: Nonsense.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task When_the_scope_is_given_Then_the_pantry_holds_what_is_in_stock_or_used_by_a_recipe_and_the_catalog_the_rest()
    {
        var mark = Mark();
        var owned = await _http.SaveAsync(Pigment(mark + " є"));
        var needed = await _http.SaveAsync(Pigment(mark + " потрібен") with { InStock = false });
        var draftOnly = await _http.SaveAsync(Pigment(mark + " чернетка") with { InStock = false });
        var onlyDeleted = await _http.SaveAsync(Pigment(mark + " видалений рецепт") with { InStock = false });
        var reference = await _http.SaveAsync(Pigment(mark + " довідник") with { InStock = false });
        var made = await _http.SaveAsync(Recipe(Unique("Зварене"), new RecipeItemDto(needed.Id, 1)));
        await RecordBatchAsync(made.Id);
        await _http.SaveAsync(Recipe(Unique("Чернетка"), new RecipeItemDto(draftOnly.Id, 1)));
        var deleted = await _http.SaveAsync(Recipe(Unique("Видалене"), new RecipeItemDto(onlyDeleted.Id, 1)));
        (await _http.DeleteAsync($"/api/recipes/{deleted.Id}")).EnsureSuccessStatusCode();

        var pantry = await ListAsync($"q={mark}&scope=pantry");
        var catalog = await ListAsync($"q={mark}&scope=catalog");
        var both = await ListAsync($"q={mark}");

        Assert.Equal(new[] { owned.Id, needed.Id, draftOnly.Id }.Order(), pantry.Items.Select(i => i.Id).Order());
        Assert.Equal(3, pantry.Total);
        Assert.Equal(new[] { onlyDeleted.Id, reference.Id }.Order(), catalog.Items.Select(i => i.Id).Order());
        Assert.Equal(5, both.Total);
    }

    [Fact]
    public async Task When_an_ingredient_is_deleted_Then_it_is_in_no_scope()
    {
        var mark = Mark();
        var gone = await _http.SaveAsync(Pigment(mark + " зник"));
        (await _http.DeleteAsync($"/api/ingredients/{gone.Id}")).EnsureSuccessStatusCode();

        Assert.Equal(0, (await ListAsync($"q={mark}&scope=pantry")).Total);
        Assert.Equal(0, (await ListAsync($"q={mark}&scope=catalog")).Total);
    }

    [Fact]
    public async Task When_the_search_has_cyrillic_in_any_case_Then_it_finds_the_name_in_any_case()
    {
        var mark = Mark();
        var lavender = await _http.SaveAsync(Pigment($"{mark} Лаванда"));
        var upper = await _http.SaveAsync(Pigment($"{mark} ЛАВАНДОВЕ ПОЛЕ"));

        foreach (var query in new[] { "лав", "ЛАВ", "Лав", "лаванда" })
        {
            var found = await ListAsync($"q={Uri.EscapeDataString(mark + " " + query)}");
            Assert.Contains(lavender.Id, found.Items.Select(i => i.Id));
        }
        var short_ = await ListAsync($"q={Uri.EscapeDataString(mark + " лавандов")}");
        Assert.Contains(upper.Id, short_.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task When_the_search_is_longer_than_100_characters_Then_the_answer_is_400()
    {
        var response = await _http.GetAsync("/api/ingredients?q=" + new string('а', 101));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_the_sort_is_missing_Then_what_made_recipes_need_comes_first_then_drafts_then_the_rest_and_name_sorts_alone()
    {
        var mark = Mark();
        var owned = await _http.SaveAsync(Pigment(mark + " А є"));
        var draft = await _http.SaveAsync(Pigment(mark + " Б чернетка") with { InStock = false });
        var made = await _http.SaveAsync(Pigment(mark + " В рецепт") with { InStock = false });
        await _http.SaveAsync(Recipe(Unique("Ч"), new RecipeItemDto(draft.Id, 1)));
        var recipe = await _http.SaveAsync(Recipe(Unique("З"), new RecipeItemDto(made.Id, 1), new RecipeItemDto(owned.Id, 1)));
        await RecordBatchAsync(recipe.Id);

        var missing = await ListAsync($"q={mark}&sort=missing");
        var name = await ListAsync($"q={mark}&sort=name");

        Assert.Equal([made.Name, draft.Name, owned.Name], Names(missing));
        Assert.Equal([owned.Name, draft.Name, made.Name], Names(name));
    }

    [Fact]
    public async Task When_the_sort_is_by_name_Then_the_ukrainian_alphabet_decides()
    {
        var mark = Mark();
        foreach (var name in new[] { "Ї", "І", "Є", "Е", "Ж" }) await _http.SaveAsync(Pigment($"{mark} {name}"));

        var sorted = await ListAsync($"q={mark}&sort=name");

        Assert.Equal(["Е", "Є", "Ж", "І", "Ї"], Names(sorted).Select(n => n[^1..]));
    }

    [Fact]
    public async Task When_skip_and_take_are_given_Then_a_page_comes_back_with_the_total_in_a_header()
    {
        var mark = Mark();
        foreach (var letter in "АБВГД") await _http.SaveAsync(Pigment($"{mark} {letter}"));

        var first = await ListAsync($"q={mark}&sort=name&take=2");
        var second = await ListAsync($"q={mark}&sort=name&skip=2&take=2");
        var last = await ListAsync($"q={mark}&sort=name&skip=4&take=2");
        var past = await ListAsync($"q={mark}&sort=name&skip=9&take=2");

        Assert.Equal(["А", "Б"], Names(first).Select(n => n[^1..]));
        Assert.Equal(["В", "Г"], Names(second).Select(n => n[^1..]));
        Assert.Equal(["Д"], Names(last).Select(n => n[^1..]));
        Assert.Empty(past.Items);
        Assert.All(new[] { first, second, last, past }, page => Assert.Equal(5, page.Total));
    }

    [Theory]
    [InlineData("take=201")]
    [InlineData("take=0")]
    [InlineData("take=-3")]
    [InlineData("skip=-1")]
    [InlineData("scope=everything")]
    [InlineData("sort=newest")]
    [InlineData("line=Nowhere")]
    public async Task When_a_parameter_is_out_of_range_Then_the_answer_is_400(string query)
    {
        var response = await _http.GetAsync("/api/ingredients?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_a_page_is_asked_Then_each_ingredient_carries_the_number_of_recipes_that_use_it_drafts_included_deleted_ones_not()
    {
        var mark = Mark();
        var oil = await _http.SaveAsync(Fragrance(mark + " спільна"));
        var unused = await _http.SaveAsync(Fragrance(mark + " нічия"));
        var soap = await _http.SaveAsync(Recipe(Unique("Мило"), new RecipeItemDto(oil.Id, 5)));
        await RecordBatchAsync(soap.Id);
        await _http.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Парфум"), new RecipeItemDto(oil.Id, 5)));
        var deleted = await _http.SaveAsync(Recipe(Unique("Видалене"), new RecipeItemDto(oil.Id, 5)));
        (await _http.DeleteAsync($"/api/recipes/{deleted.Id}")).EnsureSuccessStatusCode();

        var page = await ListAsync($"q={mark}&take=10");

        Assert.Equal(2, page.Items.Single(i => i.Id == oil.Id).RecipeCount);
        Assert.Equal(0, page.Items.Single(i => i.Id == unused.Id).RecipeCount);
    }

    [Fact]
    public async Task When_a_recipe_count_is_sent_with_a_save_Then_it_is_ignored_and_never_returned()
    {
        var mark = Mark();
        var oil = Fragrance(mark + " рахунок");

        var response = await _http.PutAsJsonAsync($"/api/ingredients/{oil.Id}", oil with { RecipeCount = 99 });
        response.EnsureSuccessStatusCode();
        var saved = (await response.Content.ReadFromJsonAsync<IngredientDto>())!;

        Assert.Null(saved.RecipeCount);
        Assert.Equal(0, (await ListAsync($"q={mark}&take=5")).Items.Single().RecipeCount);
        Assert.Null((await ListAsync($"q={mark}&line=Soap")).Items.Single().RecipeCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("q=abc")]
    [InlineData("scope=pantry&sort=missing")]
    [InlineData("line=7")]
    public async Task When_there_is_neither_a_line_nor_a_page_or_the_line_is_undefined_Then_the_answer_is_400(string query)
    {
        var response = await _http.GetAsync("/api/ingredients?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_a_line_is_listed_without_a_page_Then_it_needs_no_recipes_and_sorts_by_category_then_name()
    {
        var mark = Mark();
        var b = await _http.SaveAsync(Pigment(mark + " б"));
        var a = await _http.SaveAsync(Pigment(mark + " а"));
        var mold = await _http.SaveAsync(Mold(mark + " форма"));
        await _http.SaveAsync(Recipe(Unique("Рецепт"), new RecipeItemDto(a.Id, 1)));

        var listed = (await _http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Where(i => i.Name.StartsWith(mark)).ToList();

        Assert.Equal(3, listed.Count);
        Assert.All(listed, i => Assert.Null(i.RecipeCount));
        Assert.Equal([a.Name, b.Name], listed.Where(i => i.Category == CategoryKey.Pigment).Select(i => i.Name));
    }
}
