using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

public class RecipeApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<RecipeDto> GetAsync(Guid id) => (await _http.GetFromJsonAsync<RecipeDto>($"/api/recipes/{id}"))!;

    private async Task<string[]> ItemErrorsAsync(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors["Items"];
    }

    [Fact]
    public async Task When_a_recipe_is_read_while_it_is_being_saved_Then_no_request_fails()
    {
        // The browser auto-saves a recipe while the same recipe is read (by the screen, or by a test): both must be served.
        var pigment = await _http.SaveAsync(Pigment());
        var recipe = await _http.SaveAsync(Recipe(Unique("Читання"), new RecipeItemDto(pigment.Id, 1)));
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var writers = Enumerable.Range(0, 3).Select(w => Task.Run(async () =>
        {
            for (var n = 0; n < 40; n++)
            {
                var current = await GetAsync(recipe.Id);
                var res = await _http.PutAsJsonAsync($"/api/recipes/{recipe.Id}", current with { Items = [new RecipeItemDto(pigment.Id, n + 1)] });
                if (res.StatusCode >= HttpStatusCode.InternalServerError) failures.Add($"PUT {(int)res.StatusCode}");
            }
        }));
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            for (var n = 0; n < 120; n++)
            {
                var res = await _http.GetAsync($"/api/recipes/{recipe.Id}");
                if (!res.IsSuccessStatusCode) failures.Add($"GET {(int)res.StatusCode}");
            }
        }));

        await Task.WhenAll(writers.Concat(readers));

        Assert.Empty(failures);
    }

    [Fact]
    public async Task When_a_recipe_is_saved_Then_its_whole_composition_is_replaced()
    {
        var mold = await _http.SaveAsync(Mold());
        var soapBase = await _http.SaveAsync(SoapBase());
        var pigment = await _http.SaveAsync(Pigment());
        var oil = await _http.SaveAsync(EssentialOil());
        var saved = await _http.SaveAsync(Recipe(Unique("Склад"), new(mold.Id, 1), new(soapBase.Id, 100), new(pigment.Id, 3)));

        await _http.SaveAsync(saved with { Items = [new(oil.Id, 12), new(soapBase.Id, 90), new(mold.Id, 1)] });

        var loaded = await GetAsync(saved.Id);
        Assert.Equal([new(oil.Id, 12), new(soapBase.Id, 90), new(mold.Id, 1)], loaded.Items);
        var rows = await factory.WithDbAsync(db => db.RecipeItems.CountAsync(i => i.RecipeId == saved.Id));
        Assert.Equal(3, rows);
    }

    [Fact]
    public async Task When_a_recipe_is_saved_Then_metadata_is_kept_and_the_name_trimmed()
    {
        var recipe = Recipe("  " + Unique("Мигдаль") + "  ") with
        {
            Description = "Для сухої шкіри", Weight = 120, TimeMinutes = 45, BatchSize = 6, PhotoUrl = "/images/x.png",
        };

        var created = await _http.PutAsJsonAsync($"/api/recipes/{recipe.Id}", recipe);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var loaded = await GetAsync(recipe.Id);
        Assert.Equal(recipe with { Name = recipe.Name.Trim(), Version = loaded.Version, UpdatedAt = loaded.UpdatedAt, CreatedAt = loaded.CreatedAt, IsDraft = true },
            loaded with { Items = [] });
        Assert.NotNull(loaded.UpdatedAt);
    }

    [Fact]
    public async Task When_a_candle_is_saved_Then_the_ingredients_and_the_recipe_round_trip_in_their_own_line()
    {
        var jar = await _http.SaveAsync(Container(Unique("Склянка")));
        var wax = await _http.SaveAsync(Wax(Unique("Віск")));
        var saved = await _http.SaveAsync(Recipe(CosmeticLine.Candle, Unique("Свічка"), new(jar.Id, 1), new(wax.Id, 170)));

        var loaded = await GetAsync(saved.Id);
        var ingredients = (await _http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Candle"))!;
        var recipes = (await _http.GetFromJsonAsync<List<RecipeDto>>("/api/recipes?line=Candle"))!;
        var soap = (await _http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!;

        Assert.Equal(CosmeticLine.Candle, loaded.Line);
        Assert.Equal([new(jar.Id, 1), new(wax.Id, 170)], loaded.Items);
        Assert.Contains(ingredients, i => i.Id == jar.Id && i.Category == CategoryKey.Container && i.Capacity == 170);
        Assert.Contains(recipes, r => r.Id == saved.Id);
        Assert.DoesNotContain(soap, i => i.Id == jar.Id);
    }

    [Fact]
    public async Task When_a_container_has_no_capacity_Then_it_is_rejected_like_a_mold()
    {
        var jar = Container(Unique("Склянка")) with { Capacity = null };

        var res = await _http.PutAsJsonAsync($"/api/ingredients/{jar.Id}", jar);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task When_recipes_are_listed_by_line_Then_only_that_line_returns()
    {
        var soap = await _http.SaveAsync(Recipe(Unique("Мило")));
        var perfume = await _http.SaveAsync(Recipe(CosmeticLine.Perfume, Unique("Парфум")));

        var soapList = await _http.GetFromJsonAsync<List<RecipeDto>>("/api/recipes?line=Soap");
        var perfumeList = await _http.GetFromJsonAsync<List<RecipeDto>>("/api/recipes?line=Perfume");

        Assert.Contains(soapList!, r => r.Id == soap.Id);
        Assert.DoesNotContain(soapList!, r => r.Id == perfume.Id);
        Assert.Contains(perfumeList!, r => r.Id == perfume.Id);
        Assert.DoesNotContain(perfumeList!, r => r.Id == soap.Id);
    }

    [Fact]
    public async Task When_an_ingredient_of_a_category_the_line_does_not_use_Then_the_recipe_is_rejected()
    {
        var bottle = await _http.SaveAsync(Bottle());
        var recipe = Recipe(Unique("Чуже"), new RecipeItemDto(bottle.Id, 1));

        var errors = await ItemErrorsAsync(await _http.PutAsJsonAsync($"/api/recipes/{recipe.Id}", recipe));

        Assert.Contains(errors, e => e.Contains("не підходить для цієї лінії"));
    }

    [Fact]
    public async Task When_a_fragrance_and_an_essential_oil_are_combined_Then_the_recipe_is_rejected()
    {
        var fragrance = await _http.SaveAsync(Fragrance());
        var oil = await _http.SaveAsync(EssentialOil());
        var recipe = Recipe(Unique("Змішане"), new(fragrance.Id, 10), new(oil.Id, 10));

        var errors = await ItemErrorsAsync(await _http.PutAsJsonAsync($"/api/recipes/{recipe.Id}", recipe));

        Assert.Contains("Запашки й ефірні олії не поєднуються.", errors);
    }

    [Fact]
    public async Task When_a_deleted_or_unknown_ingredient_is_added_Then_the_recipe_is_rejected()
    {
        var pigment = await _http.SaveAsync(Pigment());
        await _http.DeleteAsync($"/api/ingredients/{pigment.Id}");
        var recipe = Recipe(Unique("Без кольору"), new RecipeItemDto(pigment.Id, 3));

        var errors = await ItemErrorsAsync(await _http.PutAsJsonAsync($"/api/recipes/{recipe.Id}", recipe));

        Assert.Contains($"Інгредієнт {pigment.Id} не знайдено.", errors);
    }

    [Fact]
    public async Task When_a_saved_recipe_changes_line_Then_it_is_rejected()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Мило")));

        var res = await _http.PutAsJsonAsync($"/api/recipes/{saved.Id}", saved with { Line = CosmeticLine.Perfume });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(CosmeticLine.Soap, (await GetAsync(saved.Id)).Line);
    }

    [Fact]
    public async Task When_a_recipe_is_deleted_Then_it_is_soft_deleted_and_cannot_be_saved_again()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Тимчасове")));

        await _http.DeleteAsync($"/api/recipes/{saved.Id}");

        var row = await factory.WithDbAsync(db => db.Recipes.IgnoreQueryFilters().SingleAsync(r => r.Id == saved.Id));
        Assert.True(row.IsDeleted);
        var res = await _http.PutAsJsonAsync($"/api/recipes/{saved.Id}", saved with { Version = row.Version });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task When_the_path_id_differs_from_the_body_Then_the_save_is_rejected()
    {
        var res = await _http.PutAsJsonAsync($"/api/recipes/{Guid.NewGuid()}", Recipe("Рецепт"));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
