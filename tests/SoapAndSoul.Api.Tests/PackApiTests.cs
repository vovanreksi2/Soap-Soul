using System.Net;
using System.Net.Http.Json;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

/// <summary>Packs of an ingredient: replaced as a set, one chosen, and the server owns where a pack came from.</summary>
public class PackApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private static PackSourceDto Site(string url = "https://www.aromasoap.com.ua/ua/lavanda.html", bool gone = false) =>
        new("aromasoap.com.ua", url, DateTimeOffset.Parse("2026-09-29T00:00:00Z"), gone);

    private static PackDto Pack(decimal quantity, decimal price, bool chosen = false, PackSourceDto? source = null, Guid? id = null) =>
        new(id ?? Guid.CreateVersion7(), quantity, price, chosen, source);

    /// <summary>A saved fragrance with a pack from the site (10 мл), an own one (50 мл, chosen) and another site pack.</summary>
    private async Task<IngredientDto> SavedWithSitePackAsync()
    {
        var oil = Fragrance(name: Unique("Лаванда")) with
        {
            Packs = [Pack(10, 45, source: Site()), Pack(50, 165, chosen: true), Pack(100, 290, source: Site("https://www.aromasoap.com.ua/ua/lavanda-100.html"))],
        };
        return await _http.SaveAsync(oil);
    }

    private async Task<IngredientDto> GetAsync(Guid id) =>
        (await _http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == id);

    [Fact]
    public async Task When_packs_are_saved_Then_they_come_back_ordered_by_size_with_their_source_and_one_chosen()
    {
        var saved = await SavedWithSitePackAsync();

        Assert.Equal([10m, 50m, 100m], saved.Packs.Select(p => p.Quantity));
        Assert.Equal(50, Assert.Single(saved.Packs, p => p.Chosen).Quantity);
        Assert.Equal(Site(), saved.Packs[0].Source);
        Assert.Null(saved.Packs[1].Source);
        Assert.Equal(saved.Packs.Select(p => p.Id), (await GetAsync(saved.Id)).Packs.Select(p => p.Id));
    }

    [Fact]
    public async Task When_a_site_pack_is_saved_unchanged_Then_the_stored_source_stays_whatever_the_client_sends()
    {
        var saved = await SavedWithSitePackAsync();
        var tampered = Site("https://www.aromasoap.com.ua/ua/other.html", gone: true) with { RefreshedAt = DateTimeOffset.Parse("2030-01-01T00:00:00Z") };

        var again = await _http.SaveAsync(saved with { Packs = [saved.Packs[0] with { Source = tampered }, saved.Packs[1], saved.Packs[2]] });

        Assert.Equal(Site(), again.Packs[0].Source);
    }

    [Fact]
    public async Task When_the_quantity_or_price_of_a_site_pack_is_edited_Then_its_source_is_cleared_for_good()
    {
        var saved = await SavedWithSitePackAsync();

        var repriced = await _http.SaveAsync(saved with { Packs = [saved.Packs[0] with { Price = 50 }, saved.Packs[1], saved.Packs[2]] });
        var resized = await _http.SaveAsync(repriced with { Packs = [repriced.Packs[0], repriced.Packs[1], repriced.Packs[2] with { Quantity = 120 }] });

        Assert.Null(repriced.Packs[0].Source);
        Assert.Equal(50, repriced.Packs[0].Price);
        Assert.NotNull(repriced.Packs[2].Source);
        Assert.Null(resized.Packs.Single(p => p.Id == saved.Packs[2].Id).Source);
        // Typing the old values back does not bring the source back by itself.
        var back = await _http.SaveAsync(resized with { Packs = [resized.Packs[0] with { Price = 45 }, resized.Packs[1], resized.Packs[2]] });
        Assert.Null(back.Packs[0].Source);
    }

    [Fact]
    public async Task When_the_previous_values_are_saved_again_Then_an_own_pack_takes_its_source_back()
    {
        var saved = await SavedWithSitePackAsync();
        var edited = await _http.SaveAsync(saved with { Packs = [saved.Packs[0] with { Price = 50 }, saved.Packs[1], saved.Packs[2]] });
        Assert.Null(edited.Packs[0].Source);

        // «Повернути» after a save sends the previous copy of the ingredient.
        var undone = await _http.SaveAsync(saved with { Version = edited.Version });

        Assert.Equal(Site(), undone.Packs[0].Source);
        Assert.Equal(45, undone.Packs[0].Price);
    }

    [Fact]
    public async Task When_a_gone_pack_is_saved_Then_the_flag_is_kept()
    {
        var oil = Fragrance(name: Unique("Зникла")) with { Packs = [Pack(30, 100, chosen: true, source: Site(gone: true))] };

        var saved = await _http.SaveAsync(oil);

        Assert.True(saved.Packs[0].Source!.Gone);
        Assert.True((await GetAsync(saved.Id)).Packs[0].Source!.Gone);
    }

    [Fact]
    public async Task When_a_pack_is_removed_or_another_is_chosen_Then_the_set_is_replaced_and_the_removed_one_is_forgotten()
    {
        var saved = await SavedWithSitePackAsync();

        var changed = await _http.SaveAsync(saved with
        {
            Packs = [saved.Packs[0] with { Chosen = true }, saved.Packs[1] with { Chosen = false }, Pack(500, 1290)],
        });

        Assert.Equal([saved.Packs[0].Id, saved.Packs[1].Id], changed.Packs.Take(2).Select(p => p.Id));
        Assert.DoesNotContain(changed.Packs, p => p.Id == saved.Packs[2].Id);
        Assert.Equal(10, Assert.Single(changed.Packs, p => p.Chosen).Quantity);
        Assert.Equal(3, changed.Packs.Count);
    }

    [Theory]
    [InlineData("http://www.aromasoap.com.ua/x")]
    [InlineData("https://evil.example/x")]
    [InlineData("javascript:alert(1)")]
    public async Task When_a_pack_source_is_not_https_on_its_site_Then_it_is_saved_without_a_source(string url)
    {
        var oil = Fragrance(name: Unique("Чужа")) with { Packs = [Pack(30, 100, chosen: true, source: Site(url))] };

        var saved = await _http.SaveAsync(oil);

        Assert.Null(saved.Packs.Single().Source);
        Assert.Null((await GetAsync(saved.Id)).Packs.Single().Source);
    }

    [Fact]
    public async Task When_a_stored_pack_source_is_invalid_Then_the_ingredient_can_still_be_saved_and_set_in_stock()
    {
        var saved = await _http.SaveAsync(Fragrance(name: Unique("Стара")) with { InStock = false, Packs = [Pack(30, 100, chosen: true, source: Site())] });
        await factory.WithDbAsync(async db =>
        {
            var pack = db.IngredientPacks.Single(p => p.IngredientId == saved.Id);
            pack.SourceUrl = "javascript:alert(1)";
            await db.SaveChangesAsync();
            return 0;
        });
        var stored = await GetAsync(saved.Id);
        Assert.Equal("javascript:alert(1)", stored.Packs[0].Source!.Url);

        var again = await _http.SaveAsync(stored with { InStock = true });

        Assert.True(again.InStock);
        Assert.Equal("javascript:alert(1)", again.Packs[0].Source!.Url);
    }

    [Fact]
    public async Task When_the_packs_are_not_one_chosen_between_one_and_thirty_Then_the_save_is_refused()
    {
        Task<HttpStatusCode> Save(params PackDto[] packs)
        {
            var oil = Fragrance(name: Unique("Фасовки")) with { Packs = packs };
            return _http.PutAsJsonAsync($"/api/ingredients/{oil.Id}", oil).ContinueWith(t => t.Result.StatusCode);
        }

        Assert.Equal(HttpStatusCode.BadRequest, await Save());
        Assert.Equal(HttpStatusCode.BadRequest, await Save(Pack(10, 45), Pack(50, 165)));
        Assert.Equal(HttpStatusCode.BadRequest, await Save(Pack(10, 45, chosen: true), Pack(50, 165, chosen: true)));
        Assert.Equal(HttpStatusCode.BadRequest, await Save(Pack(0, 45, chosen: true)));
        Assert.Equal(HttpStatusCode.Created, await Save(Pack(10, 45, chosen: true)));
    }

    [Fact]
    public async Task When_an_ingredient_is_deleted_and_restored_Then_its_packs_come_back_with_it()
    {
        var saved = await SavedWithSitePackAsync();

        (await _http.DeleteAsync($"/api/ingredients/{saved.Id}")).EnsureSuccessStatusCode();
        var restored = await (await _http.PostAsync($"/api/ingredients/{saved.Id}/restore", null)).Content.ReadFromJsonAsync<IngredientDto>();

        Assert.Equal(saved.Packs.Select(p => p.Id), restored!.Packs.Select(p => p.Id));
        Assert.Equal(Site(), restored.Packs[0].Source);
    }

    [Fact]
    public async Task When_the_chosen_pack_changes_Then_the_cost_of_the_unit_follows_it()
    {
        var saved = await SavedWithSitePackAsync();
        var big = saved.Packs[2];

        var rechosen = await _http.SaveAsync(saved with { Packs = [.. saved.Packs.Select(p => p with { Chosen = p.Id == big.Id })] });

        Assert.Equal(big.Id, rechosen.ChosenPack()!.Id);
        Assert.Equal(Domain.Costing.CostCalculator.UnitPrice(MeasureUnit.Drop, 100, 290), Domain.Costing.CostCalculator.UnitPrice(rechosen));
    }
}
