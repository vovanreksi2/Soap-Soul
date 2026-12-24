using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Tests;

/// <summary>Startup: migrations, sample data, and what the app serves besides the API.</summary>
public class HostTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task When_the_app_starts_Then_every_migration_is_applied()
    {
        factory.CreateClient();

        var pending = await factory.WithDbAsync(db => db.Database.GetPendingMigrationsAsync());

        Assert.Empty(pending);
    }

    [Fact]
    public async Task When_the_app_starts_Then_the_database_is_not_in_wal_mode()
    {
        factory.CreateClient();

        var mode = await factory.WithDbAsync(async db =>
            (await db.Database.SqlQueryRaw<string>("PRAGMA journal_mode").ToListAsync()).Single());

        Assert.Equal("delete", mode);
    }

    [Fact]
    public async Task When_the_health_check_is_called_Then_it_answers_ok()
    {
        var res = await factory.CreateClient().GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task When_the_database_is_fresh_Then_it_has_no_sample_data_unless_asked()
    {
        await using var seeded = new ApiFactory { SeedSampleData = true };
        var http = seeded.CreateClient();

        var recipes = await http.GetFromJsonAsync<List<RecipeDto>>("/api/recipes?line=Soap");
        var perfumes = await http.GetFromJsonAsync<List<RecipeDto>>("/api/recipes?line=Perfume");

        Assert.Contains(recipes!, r => r.Name == "Лавандове мило");
        Assert.Contains(perfumes!, r => r.Name == "Нічний жасмин");
        Assert.All(recipes!, r => Assert.NotEmpty(r.Items));
        // Each line has made recipes and one draft; creation times differ, so «Нещодавні» has no ties.
        foreach (var line in new[] { recipes!, perfumes! })
        {
            Assert.Single(line, r => r.IsDraft);
            Assert.Contains(line, r => r.LastBatch is not null);
            Assert.Equal(line.Count, line.Select(r => r.CreatedAt).Distinct().Count());
            Assert.All(line, r => Assert.True(r.LastBatch is null || r.LastBatch.BrewedAt > r.CreatedAt));
        }
        Assert.Equal(12, recipes!.Single(r => r.Name == "Лавандове мило").NextBatchSize());
        var soapIngredients = await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap");
        Assert.False(soapIngredients!.Single(i => i.Name == "Крафт-коробка").InStock);
        // The database of this class's own factory is separate and stays empty.
        Assert.False(await factory.WithDbAsync(db => db.Recipes.AnyAsync(r => r.Name == "Лавандове мило")));
    }

    [Theory]
    [InlineData("/soap")]
    [InlineData("/perfume/recipes/0199a000-0000-7000-8000-000000000001")]
    public async Task When_a_client_route_is_requested_Then_the_app_shell_is_returned(string url)
    {
        var res = await factory.CreateClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("_framework/blazor.webassembly.js", await res.Content.ReadAsStringAsync());
    }
}
