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
    public async Task When_a_line_is_asked_alone_Then_the_old_list_comes_back_ordered_by_category()
    {
        var response = await _http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");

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
    public async Task When_the_stock_is_given_Then_the_three_groups_partition_the_list_whatever_the_recipes_use()
    {
        var mark = Mark();
        var owned = await _http.SaveAsync(Pigment(mark + " є"));
        var ordered = await _http.SaveAsync(Pigment(mark + " замовити") with { InStock = false, ToOrder = true });
        var usedNotOwned = await _http.SaveAsync(Pigment(mark + " у рецепті") with { InStock = false });
        var reference = await _http.SaveAsync(Pigment(mark + " довідник") with { InStock = false });
        await _http.SaveAsync(Recipe(Unique("Рецепт"), new RecipeItemDto(usedNotOwned.Id, 1)));

        var toOrder = await ListAsync($"q={mark}&stock=toorder");
        var inStock = await ListAsync($"q={mark}&stock=instock");
        var orderable = await ListAsync($"q={mark}&stock=orderable");
        var all = await ListAsync($"q={mark}");

        Assert.Equal([ordered.Id], toOrder.Items.Select(i => i.Id));
        Assert.Equal([owned.Id], inStock.Items.Select(i => i.Id));
        Assert.Equal(new[] { usedNotOwned.Id, reference.Id }.Order(), orderable.Items.Select(i => i.Id).Order()); // a recipe's use does not matter
        Assert.Equal(4, all.Total);
        Assert.Equal(all.Total, toOrder.Total + inStock.Total + orderable.Total);
    }

    [Fact]
    public async Task When_an_ingredient_is_deleted_Then_it_is_in_no_group()
    {
        var mark = Mark();
        var gone = await _http.SaveAsync(Pigment(mark + " зник") with { InStock = false, ToOrder = true });
        (await _http.DeleteAsync($"/api/ingredients/{gone.Id}")).EnsureSuccessStatusCode();

        foreach (var stock in new[] { "toorder", "instock", "orderable" })
            Assert.Equal(0, (await ListAsync($"q={mark}&stock={stock}")).Total);
    }

    [Fact]
    public async Task When_the_stock_is_in_another_case_Then_it_is_accepted_and_numbers_and_unknown_names_are_400()
    {
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/api/ingredients?stock=ToOrder&take=1")).StatusCode);
        foreach (var bad in new[] { "everything", "1", "" + "-1" })
        {
            var response = await _http.GetAsync($"/api/ingredients?stock={bad}&take=1");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains($"Невідома наявність: {bad}.", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task When_an_ingredient_is_saved_to_order_Then_it_round_trips_and_in_stock_wins_over_to_order()
    {
        var mark = Mark();
        var ordered = await _http.SaveAsync(Pigment(mark + " а") with { InStock = false, ToOrder = true });
        var both = await _http.SaveAsync(Pigment(mark + " б") with { InStock = true, ToOrder = true });

        var read = (await ListAsync($"q={mark}&stock=toorder")).Items.Single();

        Assert.True(ordered.ToOrder);
        Assert.False(ordered.InStock);
        Assert.True(read.ToOrder);
        Assert.True(both.InStock);
        Assert.False(both.ToOrder); // stored as ToOrder = false
        Assert.Equal([ordered.Id], (await ListAsync($"q={mark}&stock=toorder")).Items.Select(i => i.Id));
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
    public async Task When_a_page_is_asked_Then_it_is_ordered_by_name_whatever_the_category_and_the_ukrainian_alphabet_decides()
    {
        var mark = Mark();
        foreach (var name in new[] { "Ї", "І", "Є", "Е", "Ж" }) await _http.SaveAsync(Pigment($"{mark} {name}"));
        await _http.SaveAsync(Mold($"{mark} А")); // another category, first by name

        var sorted = await ListAsync($"q={mark}&take=10");

        Assert.Equal(["А", "Е", "Є", "Ж", "І", "Ї"], Names(sorted).Select(n => n[^1..]));
    }

    [Fact]
    public async Task When_skip_and_take_are_given_Then_a_page_comes_back_with_the_total_in_a_header()
    {
        var mark = Mark();
        foreach (var letter in "АБВГД") await _http.SaveAsync(Pigment($"{mark} {letter}"));

        var first = await ListAsync($"q={mark}&take=2");
        var second = await ListAsync($"q={mark}&skip=2&take=2");
        var last = await ListAsync($"q={mark}&skip=4&take=2");
        var past = await ListAsync($"q={mark}&skip=9&take=2");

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
    [InlineData("stock=everything")]
    [InlineData("line=Nowhere")]
    public async Task When_a_parameter_is_out_of_range_Then_the_answer_is_400(string query)
    {
        var response = await _http.GetAsync("/api/ingredients?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("q=abc")]
    [InlineData("stock=toorder")]
    [InlineData("line=7")]
    public async Task When_there_is_neither_a_line_nor_a_page_or_the_line_is_undefined_Then_the_answer_is_400(string query)
    {
        var response = await _http.GetAsync("/api/ingredients?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task When_a_line_is_listed_without_a_page_Then_it_sorts_by_category_then_name()
    {
        var mark = Mark();
        var b = await _http.SaveAsync(Pigment(mark + " б"));
        var a = await _http.SaveAsync(Pigment(mark + " а"));
        var mold = await _http.SaveAsync(Mold(mark + " форма"));
        await _http.SaveAsync(Recipe(Unique("Рецепт"), new RecipeItemDto(a.Id, 1)));

        var listed = (await _http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Where(i => i.Name.StartsWith(mark)).ToList();

        Assert.Equal(3, listed.Count);
        Assert.Equal([a.Name, b.Name], listed.Where(i => i.Category == CategoryKey.Pigment).Select(i => i.Name));
    }
}
