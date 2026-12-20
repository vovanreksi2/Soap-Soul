using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

public class IngredientApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<List<IngredientDto>> ListAsync(CosmeticLine line) =>
        (await _http.GetFromJsonAsync<List<IngredientDto>>($"/api/ingredients?line={line}"))!;

    [Fact]
    public async Task When_a_new_ingredient_is_saved_twice_Then_it_is_created_then_updated_with_a_new_version()
    {
        var mold = Mold(Unique("  Кругла  "));

        var created = await _http.PutAsJsonAsync($"/api/ingredients/{mold.Id}", mold);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal($"/api/ingredients/{mold.Id}", created.Headers.Location?.OriginalString);
        var first = (await created.Content.ReadFromJsonAsync<IngredientDto>())!;
        Assert.Equal(mold.Name.Trim(), first.Name);
        Assert.NotNull(first.Version);

        var updated = await _http.PutAsJsonAsync($"/api/ingredients/{mold.Id}", first with { Packs = [first.Packs[0] with { Price = 250 }] });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var second = (await updated.Content.ReadFromJsonAsync<IngredientDto>())!;
        Assert.Equal(250, second.ChosenPack()!.Price);
        Assert.NotEqual(first.Version, second.Version);

        AssertSame(second, (await ListAsync(CosmeticLine.Soap)).Single(i => i.Id == mold.Id));
    }

    [Fact]
    public async Task When_an_ingredient_is_saved_Then_its_stock_flag_is_kept_and_defaults_to_in_stock()
    {
        var mold = await _http.SaveAsync(Mold(Unique("Зірка")));
        Assert.True(mold.InStock);

        var reference = await _http.SaveAsync(mold with { InStock = false });
        Assert.False((await ListAsync(CosmeticLine.Soap)).Single(i => i.Id == mold.Id).InStock);

        // Clients that predate the flag leave it out; saving must not take the ingredient out of stock.
        var id = Guid.CreateVersion7();
        var res = await _http.PutAsJsonAsync($"/api/ingredients/{id}", new
        {
            id, line = "Soap", category = "Mold", name = Unique("Без прапорця"), unit = "Piece",
            typicalAmount = 1, packs = new[] { new { id = Guid.CreateVersion7(), quantity = 1, price = 100, chosen = true } },
            capacity = 90, usesPerItem = 100,
        });
        res.EnsureSuccessStatusCode();
        Assert.True((await res.Content.ReadFromJsonAsync<IngredientDto>())!.InStock);
        Assert.False(reference.InStock);
    }

    [Fact]
    public async Task When_a_client_from_before_the_packs_saves_Then_the_missing_packs_are_a_validation_problem()
    {
        var id = Guid.CreateVersion7();
        var res = await _http.PutAsJsonAsync($"/api/ingredients/{id}", new
        {
            id, line = "Soap", category = "Mold", name = Unique("Стара форма"), unit = "Piece",
            typicalAmount = 1, purchaseQuantity = 1, purchasePrice = 100, capacity = 90, usesPerItem = 100,
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Packs", (await res.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [Theory]
    [InlineData(0, HttpStatusCode.Created)]
    [InlineData(-1, HttpStatusCode.BadRequest)]
    public async Task When_a_by_hand_candle_ingredient_is_saved_Then_a_zero_portion_is_accepted_and_a_negative_one_is_not(int portion, HttpStatusCode expected)
    {
        var id = Guid.CreateVersion7();
        var res = await _http.PutAsJsonAsync($"/api/ingredients/{id}", new
        {
            id, category = "CandleFragrance", name = Unique("Запашка"), unit = "Gram", typicalAmount = portion,
            purchaseQuantity = 100, purchasePrice = 90, usesPerItem = 1,
            packs = new[] { new { id = Guid.CreateVersion7(), quantity = 100, price = 90, chosen = true } },
        });

        Assert.Equal(expected, res.StatusCode);
        if (expected == HttpStatusCode.BadRequest)
            Assert.Contains("TypicalAmount", (await res.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [Fact]
    public async Task When_ingredients_are_listed_by_line_Then_only_that_line_returns_ordered_by_category_then_name()
    {
        var suffix = Unique("");
        var soapBase = await _http.SaveAsync(SoapBase("Ялиця" + suffix));
        var moldB = await _http.SaveAsync(Mold("Бджілка" + suffix));
        var moldA = await _http.SaveAsync(Mold("Абрикос" + suffix));
        var bottle = await _http.SaveAsync(Bottle("Флакон" + suffix));

        var soap = (await ListAsync(CosmeticLine.Soap)).Where(i => i.Name.EndsWith(suffix)).Select(i => i.Id);
        var perfume = (await ListAsync(CosmeticLine.Perfume)).Where(i => i.Name.EndsWith(suffix)).Select(i => i.Id);

        Assert.Equal([moldA.Id, moldB.Id, soapBase.Id], soap);
        Assert.Equal([bottle.Id], perfume);
    }

    [Fact]
    public async Task When_a_stale_version_is_saved_Then_409_returns_the_current_copy()
    {
        var first = await _http.SaveAsync(Pigment(Unique("Мідь")));
        var second = await _http.SaveAsync(first with { Name = "Мідь нова" });

        var res = await _http.PutAsJsonAsync($"/api/ingredients/{first.Id}", first with { Name = "Застаріла" });

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        var current = (await res.Content.ReadFromJsonAsync<IngredientDto>())!;
        AssertSame(second, current);
    }

    [Fact]
    public async Task When_the_same_version_is_saved_concurrently_Then_only_one_save_wins()
    {
        var saved = await _http.SaveAsync(Pigment(Unique("Охра")));

        var results = await Task.WhenAll(Enumerable.Range(1, 2).Select(n =>
            _http.PutAsJsonAsync($"/api/ingredients/{saved.Id}", saved with { Name = $"Охра {n}" })));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task When_an_ingredient_is_invalid_Then_the_problem_fields_are_returned()
    {
        var bad = Mold(" ") with { Unit = MeasureUnit.Gram, Capacity = 0, Packs = [] };

        var res = await _http.PutAsJsonAsync($"/api/ingredients/{bad.Id}", bad);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var problem = (await res.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Equal(["Capacity", "Name", "Packs", "Unit"], problem.Errors.Keys.Order());
    }

    [Fact]
    public async Task When_a_colour_is_saved_Then_it_comes_back_upper_case_and_can_be_cleared()
    {
        var saved = await _http.SaveAsync(Pigment(Unique("Бузок")) with { Color = "#b49be6" });
        Assert.Equal("#B49BE6", saved.Color);
        Assert.Equal("#B49BE6", (await ListAsync(CosmeticLine.Soap)).Single(i => i.Id == saved.Id).Color);

        var cleared = await _http.SaveAsync(saved with { Color = null });

        Assert.Null(cleared.Color);
    }

    [Fact]
    public async Task When_the_colour_is_malformed_Then_the_ingredient_is_rejected_with_the_colour_field()
    {
        var bad = Pigment(Unique("Погана")) with { Color = "red;background:url(x)" };

        var res = await _http.PutAsJsonAsync($"/api/ingredients/{bad.Id}", bad);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var problem = (await res.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Equal(["Color"], problem.Errors.Keys);
    }

    [Fact]
    public async Task When_a_mold_has_a_colour_Then_the_ingredient_is_rejected()
    {
        var mold = Mold(Unique("Кольорова форма")) with { Color = "#AABBCC" };

        var res = await _http.PutAsJsonAsync($"/api/ingredients/{mold.Id}", mold);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Color", (await res.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
    }

    [Fact]
    public async Task When_the_category_is_not_defined_Then_the_ingredient_is_rejected()
    {
        var unknown = Bottle() with { Category = (CategoryKey)999 };

        var res = await _http.PutAsJsonAsync($"/api/ingredients/{unknown.Id}", unknown);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Невідома категорія.", (await res.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors["Category"]);
    }

    [Fact]
    public async Task When_a_saved_ingredient_changes_category_Then_it_is_rejected()
    {
        var fragrance = await _http.SaveAsync(Fragrance(name: Unique("Ваніль")));

        var res = await _http.PutAsJsonAsync($"/api/ingredients/{fragrance.Id}", fragrance with { Category = CategoryKey.EssentialOil });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task When_the_path_id_differs_from_the_body_Then_the_save_is_rejected()
    {
        var res = await _http.PutAsJsonAsync($"/api/ingredients/{Guid.NewGuid()}", Pigment());

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task When_an_ingredient_is_deleted_Then_it_stays_in_the_database_but_cannot_be_saved_again()
    {
        var oil = await _http.SaveAsync(EssentialOil(Unique("Евкаліпт")));

        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync($"/api/ingredients/{oil.Id}")).StatusCode);

        var row = await factory.WithDbAsync(db => db.Ingredients.IgnoreQueryFilters().SingleAsync(i => i.Id == oil.Id));
        Assert.True(row.IsDeleted);
        Assert.DoesNotContain(await ListAsync(CosmeticLine.Soap), i => i.Id == oil.Id);
        var res = await _http.PutAsJsonAsync($"/api/ingredients/{oil.Id}", oil with { Version = row.Version });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task When_an_unknown_ingredient_is_deleted_Then_nothing_breaks() =>
        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync($"/api/ingredients/{Guid.NewGuid()}")).StatusCode);
}
