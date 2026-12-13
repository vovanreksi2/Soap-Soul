using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Api.Sites;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Tests;

/// <summary>
/// «Ціни з сайтів» against the fake site (<see cref="FakeSite"/>). Every test has its own factory (the refresh reads, marks and
/// adds across the whole line), and its pause is 0 unless the test is about the pause.
/// </summary>
public class PriceRefreshApiTests
{
    private const string Site = AromasoapReader.SiteName;
    private static readonly DateTimeOffset Old = new(2026, 9, 29, 0, 0, 0, TimeSpan.Zero);

    private static string UrlOf(string file, string name) =>
        AromasoapReader.ParseListing(FakeSite.Fixture(file)).Single(c => c.Name == name).Url;

    private static readonly string Crystal = UrlOf("soap-bases.html", "Основа для мила Crystal прозора");   // 500 г 180, 1 кг 330, 5 кг 1500
    private static readonly string Lavender = UrlOf("fragrances.html", "Лаванда запашка (ароматизатор)");   // 10 мл 85, 50 мл 330, 1 л 4500
    private static readonly string Gold = UrlOf("pigments.html", "Пігмент перламутровий золотий");          // 5 г 40, 10 г 70

    private static PackDto SitePack(decimal quantity, decimal price, string url, bool chosen = false, bool gone = false) =>
        new(Guid.CreateVersion7(), quantity, price, chosen, new PackSourceDto(Site, url, Old, gone));

    private static IngredientDto Base(string name, params PackDto[] packs) =>
        new(Guid.CreateVersion7(), CategoryKey.SoapBase, TestCatalog.Unique(name), MeasureUnit.Gram, 100, packs, null, 1, null, false);

    private static async Task<PriceRefreshDto> RefreshAsync(HttpClient http, Guid? ingredient = null, Guid? id = null)
    {
        var response = await http.PutAsJsonAsync($"/api/price-refreshes/{id ?? Guid.CreateVersion7()}", new PriceRefreshRequest(ingredient));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PriceRefreshDto>())!;
    }

    private static async Task<IngredientDto> GetAsync(HttpClient http, Guid id) =>
        (await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!.Single(i => i.Id == id);

    private static async Task<List<IngredientDto>> AllAsync(HttpClient http) =>
        (await http.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients?line=Soap"))!;

    private static PackDto Pack(IngredientDto i, decimal quantity) => i.Packs.Single(p => p.Quantity == quantity);

    [Fact]
    public async Task When_one_ingredient_is_refreshed_Then_its_price_changes_new_sizes_become_tiles_and_the_chosen_pack_stays()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));

        var result = await RefreshAsync(http, saved.Id);

        Assert.Equal(1, result.Changed);
        Assert.Empty(result.Failed);
        var now = await GetAsync(http, saved.Id);
        Assert.NotEqual(saved.Version, now.Version);
        Assert.Equal([500m, 1000m, 5000m], now.Packs.Select(p => p.Quantity));
        Assert.Equal(330m, Pack(now, 1000).Price);
        Assert.True(Pack(now, 1000).Chosen);
        Assert.Equal(saved.Packs.Single().Id, now.ChosenPack()!.Id);
        Assert.All(new[] { 500m, 5000m }, q =>
        {
            Assert.False(Pack(now, q).Chosen);
            Assert.Equal(Crystal, Pack(now, q).Source!.Url);
            Assert.Equal((180m, 1500m), (Pack(now, 500).Price, Pack(now, 5000).Price));
        });
        Assert.All(now.Packs, p => Assert.True(p.Source!.RefreshedAt > DateTimeOffset.UtcNow.AddMinutes(-1)));
    }

    [Fact]
    public async Task When_nothing_changed_Then_the_count_is_0_the_date_moves_and_the_version_stays()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(500, 180, Crystal), SitePack(1000, 330, Crystal, chosen: true), SitePack(5000, 1500, Crystal)));

        var result = await RefreshAsync(http, saved.Id);

        Assert.Equal(0, result.Changed);
        var now = await GetAsync(http, saved.Id);
        Assert.Equal(saved.Version, now.Version);
        Assert.All(now.Packs, p => Assert.True(p.Source!.RefreshedAt > Old));
    }

    [Fact]
    public async Task When_a_pack_is_not_on_the_site_Then_it_is_marked_gone_and_the_mark_goes_when_it_is_back()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 330, Crystal, chosen: true), SitePack(250, 99, Crystal)));

        Assert.Equal(1, (await RefreshAsync(http, saved.Id)).Changed);

        var gone = await GetAsync(http, saved.Id);
        Assert.True(Pack(gone, 250).Source!.Gone);
        Assert.Equal(99m, Pack(gone, 250).Price);
        Assert.Equal(Old, Pack(gone, 250).Source!.RefreshedAt);
        Assert.False(Pack(gone, 1000).Source!.Gone);

        factory.Site.Page(FakeSite.CategoryUrl("osnova-dlya-myla"), FakeSite.Fixture("soap-bases.html")
            .Replace("""<input id="variant_210" ""","""<input id="variant_2100" data-price="95.00"><div class="var_label_title">250г</div><input id="variant_210" """));
        Assert.Equal(1, (await RefreshAsync(http, saved.Id)).Changed);

        var back = await GetAsync(http, saved.Id);
        Assert.False(Pack(back, 250).Source!.Gone);
        Assert.Equal(95m, Pack(back, 250).Price);
    }

    [Fact]
    public async Task When_a_whole_product_is_gone_Then_all_its_site_packs_are_marked()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 330, Crystal, chosen: true),
            SitePack(2000, 99, "https://www.aromasoap.com.ua/ua/osnova-dlya-myla/removed.html")));

        await RefreshAsync(http, saved.Id);

        var now = await GetAsync(http, saved.Id);
        Assert.False(Pack(now, 1000).Source!.Gone);
        Assert.True(Pack(now, 2000).Source!.Gone);
    }

    [Fact]
    public async Task When_a_pack_is_the_owners_own_Then_a_refresh_never_touches_it_and_adds_no_second_pack_of_that_size()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var own = new PackDto(Guid.CreateVersion7(), 500, 999, false); // typed by hand: no source
        var saved = await http.SaveAsync(Base("Основа", own, SitePack(1000, 330, Crystal, chosen: true)));

        await RefreshAsync(http, saved.Id);

        var now = await GetAsync(http, saved.Id);
        Assert.Equal(own, Pack(now, 500));
        Assert.Equal([500m, 1000m, 5000m], now.Packs.Select(p => p.Quantity));
    }

    [Fact]
    public async Task When_a_site_pack_was_removed_by_hand_Then_the_next_refresh_adds_it_again()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(500, 180, Crystal), SitePack(1000, 330, Crystal, chosen: true)));
        var removed = await http.SaveAsync(saved with { Packs = [.. saved.Packs.Where(p => p.Quantity != 500)] });

        await RefreshAsync(http, saved.Id);

        var now = await GetAsync(http, saved.Id);
        Assert.Contains(now.Packs, p => p.Quantity == 500 && !p.Chosen && p.Source is not null);
        Assert.NotEqual(removed.Version, now.Version);
    }

    [Fact]
    public async Task When_a_catalog_entry_lost_all_its_site_packs_Then_the_next_refresh_adds_the_sizes_back_as_tiles_and_not_the_product_again()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var id = CatalogSeed.IdFor(Crystal);
        var own = new PackDto(Guid.CreateVersion7(), 1000, 320, true, null);
        var saved = await http.SaveAsync(Base("Основа", own) with { Id = id });

        await RefreshAsync(http);

        var now = await GetAsync(http, id);
        Assert.Equal([500m, 1000m, 5000m], now.Packs.Select(p => p.Quantity));
        Assert.Equal(own.Id, now.ChosenPack()!.Id);
        Assert.Null(Pack(now, 1000).Source); // its own pack keeps its price and has no source
        Assert.Equal(320m, Pack(now, 1000).Price);
        Assert.All(new[] { 500m, 5000m }, q => Assert.Equal(Crystal, Pack(now, q).Source!.Url));
        Assert.Single(await AllAsync(http), i => i.Id == id);
        Assert.NotEqual(saved.Version, now.Version);
    }

    [Fact]
    public async Task When_the_ingredient_has_30_packs_Then_no_tile_is_added()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var packs = Enumerable.Range(1, 30).Select(i => SitePack(i * 7, 10 + i, Crystal, chosen: i == 1)).ToArray();
        var saved = await http.SaveAsync(Base("Основа", packs));

        await RefreshAsync(http, saved.Id);

        Assert.Equal(30, (await GetAsync(http, saved.Id)).Packs.Count);
    }

    [Fact]
    public async Task When_the_whole_site_is_refreshed_Then_new_products_join_the_reference_out_of_stock_with_their_pack_and_colour()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var expected = (await new AromasoapReader(new HttpClient(factory.Site) { BaseAddress = new Uri(AromasoapReader.BaseUrl) })
            .ReadAsync(_ => true, new HashSet<string>(), default)).ToList();

        var result = await RefreshAsync(http);

        Assert.Equal(expected.Count, result.Changed);
        var soap = await AllAsync(http);
        Assert.Equal(expected.Count, soap.Count);
        Assert.All(soap, i => Assert.False(i.InStock));
        var lavender = soap.Single(i => i.Id == CatalogSeed.IdFor(Lavender));
        Assert.Equal(("Лаванда", CategoryKey.Fragrance, MeasureUnit.Drop), (lavender.Name, lavender.Category, lavender.Unit));
        Assert.Equal(3, lavender.Packs.Count);
        var chosen = lavender.ChosenPack()!;
        Assert.Equal((10m, 85m, lavender.Id), (chosen.Quantity, chosen.Price, chosen.Id));
        Assert.Equal((Site, Lavender), (chosen.Source!.Site, chosen.Source.Url));
        Assert.All(lavender.Packs.Where(p => p.Id != chosen.Id), p => Assert.False(p.Chosen));
        var gold = soap.Single(i => i.Id == CatalogSeed.IdFor(Gold));
        Assert.Equal("#C9A64A", gold.Color);
        Assert.StartsWith("https://www.aromasoap.com.ua/files/", gold.PhotoUrl);
        var heart = soap.Single(i => i.Name == "Силіконова форма Серце");
        Assert.Equal((35m, 100), (heart.Capacity, heart.UsesPerItem));
        Assert.Equal(1, Assert.Single(heart.Packs).Quantity);
    }

    [Fact]
    public async Task When_a_product_was_deleted_or_the_name_is_taken_Then_the_refresh_does_not_add_it()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        // A catalog entry the owner deleted (its id comes from the URL) and an own ingredient with the name of another product.
        var deleted = new IngredientDto(CatalogSeed.IdFor(Lavender), CategoryKey.Fragrance, "Моя лаванда", MeasureUnit.Drop, 10,
            [SitePack(10, 85, Lavender, chosen: true)], null, 1, null, false);
        await http.SaveAsync(deleted);
        (await http.DeleteAsync($"/api/ingredients/{deleted.Id}")).EnsureSuccessStatusCode();
        var named = await http.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.Extract, "екстракт ЛАВАНДИ",
            MeasureUnit.Milliliter, 3, TestCatalog.Packs(50, 100), null, 1, null));

        await RefreshAsync(http);

        var soap = await AllAsync(http);
        Assert.DoesNotContain(soap, i => i.Id == deleted.Id);
        Assert.Single(soap, i => i.Category == CategoryKey.Extract && i.Name.Equals("Екстракт лаванди", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(named.Id, soap.Single(i => i.Category == CategoryKey.Extract && i.Name.Contains("лаванди", StringComparison.OrdinalIgnoreCase)).Id);
    }

    [Fact]
    public async Task When_an_own_fragrance_has_the_name_of_a_new_product_Then_the_refresh_does_not_add_it_to_any_line()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        // Fragrances are one category for soap and perfume: the name check is by category, whichever line the owner made it in.
        var own = await http.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.Fragrance, "ЛАВАНДА",
            MeasureUnit.Drop, 10, TestCatalog.Packs(10, 90), null, 1, null));

        await RefreshAsync(http);

        foreach (var line in new[] { "Soap", "Perfume" })
        {
            var fragrances = (await http.GetFromJsonAsync<List<IngredientDto>>($"/api/ingredients?line={line}"))!.Where(i => i.Category == CategoryKey.Fragrance).ToList();
            Assert.Equal(own.Id, Assert.Single(fragrances, i => i.Name.Equals("Лаванда", StringComparison.OrdinalIgnoreCase)).Id);
            Assert.DoesNotContain(fragrances, i => i.Id == CatalogSeed.IdFor(Lavender));
        }
    }

    [Fact]
    public async Task When_the_site_lists_almost_none_of_the_seeded_products_Then_the_guard_fails_the_site_and_adds_nothing()
    {
        await using var factory = new ApiFactory { SeedCatalog = true };
        var http = factory.CreateClient();
        var seededCount = (await AllAsync(http)).Count;
        // The fake site lists one of the seeded soap bases only: the 62 others would all become «немає на сайті».
        var entry = CatalogSeed.Entries.First(e => e.Category == CategoryKey.SoapBase);
        var listing = $"""<div class="preview fn_product"><a class="product_name" data-product="1" href="{entry.Source.Replace(AromasoapReader.BaseUrl, "")}">{entry.Name}</a><input id="variant_1" data-price="{entry.PurchasePrice + 7}"><div class="var_label_title">{entry.PurchaseQuantity}г</div></div>""";
        factory.Site.Page(FakeSite.CategoryUrl("osnova-dlya-myla"), listing);

        var result = await RefreshAsync(http);

        Assert.Equal([Site], result.Failed);
        Assert.Equal(0, result.Changed);
        Assert.Equal(seededCount, (await AllAsync(http)).Count);
    }

    [Fact]
    public async Task When_a_page_is_empty_or_most_products_are_missing_Then_the_site_fails_and_nothing_is_written()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        // 12 products of the pigment line that the site does not list: more than max(10, half).
        var linked = new List<IngredientDto>();
        for (var i = 0; i < 12; i++)
            linked.Add(await http.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.Pigment, TestCatalog.Unique("Барвник"),
                MeasureUnit.Gram, 1, [SitePack(5, 40, $"https://www.aromasoap.com.ua/ua/krasiteli/old-{i}.html", chosen: true)], null, 1, null, false)));
        linked.Add(await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true))));
        var before = await AllAsync(http);

        var result = await RefreshAsync(http);

        Assert.Equal([Site], result.Failed);
        Assert.Equal(0, result.Changed);
        Assert.Equal(before.Count, (await AllAsync(http)).Count);
        foreach (var b in before) Assert.Equal(b.Version, (await GetAsync(http, b.Id)).Version);
    }

    [Fact]
    public async Task When_products_are_already_marked_gone_Then_they_do_not_count_for_the_guard()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        for (var i = 0; i < 12; i++)
            await http.SaveAsync(new IngredientDto(Guid.CreateVersion7(), CategoryKey.Pigment, TestCatalog.Unique("Барвник"),
                MeasureUnit.Gram, 1, [SitePack(5, 40, $"https://www.aromasoap.com.ua/ua/krasiteli/old-{i}.html", chosen: true, gone: true)], null, 1, null, false));
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));

        var result = await RefreshAsync(http);

        Assert.Empty(result.Failed);
        Assert.Equal(330m, Pack(await GetAsync(http, saved.Id), 1000).Price);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("500")]
    [InlineData("redirect")]
    [InlineData("oversize")]
    public async Task When_a_page_is_unusable_Then_the_site_fails_and_nothing_changes(string kind)
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));
        var url = FakeSite.CategoryUrl("ekstrakty");
        switch (kind)
        {
            case "empty": factory.Site.Page(url, "<html>Технічні роботи</html>"); break;
            case "500": factory.Site.Status(url, HttpStatusCode.InternalServerError); break;
            case "redirect": factory.Site.Status(url, HttpStatusCode.Redirect); break;
            default: factory.Site.Oversize(url); break;
        }

        var result = await RefreshAsync(http);

        Assert.Equal([Site], result.Failed);
        Assert.Equal(0, result.Changed);
        var now = await GetAsync(http, saved.Id);
        Assert.Equal(saved.Version, now.Version);
        Assert.Equal(300m, Pack(now, 1000).Price);
        Assert.Single(await AllAsync(http));
    }

    [Fact]
    public async Task When_one_ingredient_is_refreshed_Then_only_that_one_changes_and_no_product_is_added()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var first = await http.SaveAsync(Base("Перша", SitePack(1000, 300, Crystal, chosen: true)));
        var second = await http.SaveAsync(Base("Друга", SitePack(1000, 300, Crystal, chosen: true)));

        var result = await RefreshAsync(http, first.Id);

        Assert.Equal(1, result.Changed);
        Assert.Equal(330m, Pack(await GetAsync(http, first.Id), 1000).Price);
        var untouched = await GetAsync(http, second.Id);
        Assert.Equal(second.Version, untouched.Version);
        Assert.Equal(300m, Pack(untouched, 1000).Price);
        Assert.Equal(2, (await AllAsync(http)).Count);
    }

    [Fact]
    public async Task When_an_ingredient_has_no_site_pack_Then_refreshing_it_reads_nothing()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var own = await http.SaveAsync(TestCatalog.SoapBase(TestCatalog.Unique("Своя")));

        var result = await RefreshAsync(http, own.Id);

        Assert.Equal(0, result.Changed);
        Assert.Empty(result.Failed);
        Assert.Equal(0, factory.Site.RequestCount);
    }

    [Fact]
    public async Task When_the_request_is_wrong_Then_an_empty_id_is_400_and_an_unknown_ingredient_is_404()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync($"/api/price-refreshes/{Guid.Empty}", new PriceRefreshRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PutAsJsonAsync($"/api/price-refreshes/{Guid.CreateVersion7()}", new PriceRefreshRequest(Guid.CreateVersion7()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.DeleteAsync($"/api/price-refreshes/{Guid.CreateVersion7()}")).StatusCode);
        Assert.Equal(0, factory.Site.RequestCount);
    }

    [Fact]
    public async Task When_the_same_refresh_id_is_sent_again_Then_the_stored_result_comes_back_without_reading()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));
        var id = Guid.CreateVersion7();
        var first = await RefreshAsync(http, saved.Id, id);
        var requests = factory.Site.RequestCount;

        var again = await RefreshAsync(http, saved.Id, id);

        Assert.Equal((id, 1, 0), (again.Id, again.Changed, again.Failed.Count));
        Assert.Equal(first.Changed, again.Changed);
        Assert.Equal(requests, factory.Site.RequestCount);
    }

    [Fact]
    public async Task When_refreshes_come_within_the_pause_Then_the_site_is_read_once_even_when_the_read_failed()
    {
        await using var factory = new ApiFactory { PauseMinutes = 5 };
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));
        var other = await http.SaveAsync(Base("Інша", SitePack(1000, 310, Crystal, chosen: true)));

        var results = await Task.WhenAll(RefreshAsync(http, saved.Id), RefreshAsync(http, other.Id));

        Assert.All(results, r => Assert.Equal(1, r.Changed));
        var requests = factory.Site.RequestCount;
        Assert.Equal(5 + 3, requests); // five category pages and the three mold pages that name no weight: one read
        await RefreshAsync(http, saved.Id);
        Assert.Equal(requests, factory.Site.RequestCount);
        Assert.Equal(330m, Pack(await GetAsync(http, other.Id), 1000).Price);
    }

    [Fact]
    public async Task When_a_read_failed_Then_it_is_reused_for_the_pause_too()
    {
        await using var factory = new ApiFactory { PauseMinutes = 5 };
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));
        factory.Site.Down();
        Assert.Equal([Site], (await RefreshAsync(http, saved.Id)).Failed);
        var requests = factory.Site.RequestCount;

        var again = await RefreshAsync(http, saved.Id);

        Assert.Equal([Site], again.Failed);
        Assert.Equal(requests, factory.Site.RequestCount);
    }

    [Fact]
    public async Task When_a_read_is_reused_Then_unchanged_packs_keep_the_date_of_that_read_and_the_version()
    {
        await using var factory = new ApiFactory { PauseMinutes = 5 };
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(500, 180, Crystal), SitePack(1000, 330, Crystal, chosen: true), SitePack(5000, 1500, Crystal)));
        await RefreshAsync(http, saved.Id);
        var first = await GetAsync(http, saved.Id);
        Assert.All(first.Packs, p => Assert.True(p.Source!.RefreshedAt > Old));

        await Task.Delay(20);
        await RefreshAsync(http, saved.Id);

        var second = await GetAsync(http, saved.Id);
        Assert.Equal(first.Version, second.Version);
        Assert.Equal(first.Packs.Select(p => p.Source!.RefreshedAt), second.Packs.Select(p => p.Source!.RefreshedAt));
    }

    [Fact]
    public async Task When_the_site_is_read_Then_the_request_looks_like_a_browser()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));

        await RefreshAsync(http, saved.Id);

        Assert.All(factory.Site.UserAgents, ua => Assert.Equal("Mozilla/5.0", ua));
        Assert.NotEmpty(factory.Site.UserAgents);
    }

    [Fact]
    public async Task When_the_pause_is_over_Then_the_site_is_read_again()
    {
        await using var factory = new ApiFactory(); // pause 0
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));
        await RefreshAsync(http, saved.Id);
        var requests = factory.Site.RequestCount;

        await RefreshAsync(http, saved.Id);

        Assert.Equal(requests * 2 - 1, factory.Site.RequestCount); // the mold page that gave no weight is not asked again
    }

    [Fact]
    public async Task When_a_refresh_is_undone_Then_prices_marks_and_added_tiles_go_back_and_the_dates_stay()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true), SitePack(250, 99, Crystal)));
        var id = Guid.CreateVersion7();
        var result = await RefreshAsync(http, saved.Id, id);
        Assert.Equal(1, result.Changed);

        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/price-refreshes/{id}")).StatusCode);

        var now = await GetAsync(http, saved.Id);
        Assert.Equal([250m, 1000m], now.Packs.Select(p => p.Quantity));
        Assert.Equal(300m, Pack(now, 1000).Price);
        Assert.False(Pack(now, 250).Source!.Gone);
        Assert.True(Pack(now, 1000).Source!.RefreshedAt > Old); // the dates stay: the site was read
        Assert.NotEqual(saved.Version, now.Version);
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/price-refreshes/{id}")).StatusCode); // idempotent
        Assert.Equal(2, (await GetAsync(http, saved.Id)).Packs.Count);
    }

    [Fact]
    public async Task When_a_refresh_is_undone_Then_an_ingredient_saved_since_is_left_alone()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var mine = await http.SaveAsync(Base("Моя", SitePack(1000, 300, Crystal, chosen: true)));
        var theirs = await http.SaveAsync(Base("Інша", SitePack(1000, 300, Crystal, chosen: true)));
        var id = Guid.CreateVersion7();
        await RefreshAsync(http, null, id);
        var edited = await http.SaveAsync((await GetAsync(http, theirs.Id)) with { InStock = true });

        (await http.DeleteAsync($"/api/price-refreshes/{id}")).EnsureSuccessStatusCode();

        Assert.Equal(300m, Pack(await GetAsync(http, mine.Id), 1000).Price);
        var kept = await GetAsync(http, theirs.Id);
        Assert.Equal(edited.Version, kept.Version);
        Assert.Equal(330m, Pack(kept, 1000).Price);
        Assert.Equal(3, kept.Packs.Count);
    }

    [Fact]
    public async Task When_a_refresh_is_undone_but_everything_was_saved_since_Then_it_answers_409_and_keeps_answering_so()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var saved = await http.SaveAsync(Base("Основа", SitePack(1000, 300, Crystal, chosen: true)));
        var id = Guid.CreateVersion7();
        await RefreshAsync(http, saved.Id, id);
        var edited = await http.SaveAsync((await GetAsync(http, saved.Id)) with { InStock = true });

        Assert.Equal(HttpStatusCode.Conflict, (await http.DeleteAsync($"/api/price-refreshes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.DeleteAsync($"/api/price-refreshes/{id}")).StatusCode);
        Assert.Equal(edited.Version, (await GetAsync(http, saved.Id)).Version);
    }

    [Fact]
    public async Task When_a_refresh_is_undone_Then_new_entries_go_unless_they_were_used_or_edited_and_can_be_added_again()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        var id = Guid.CreateVersion7();
        var result = await RefreshAsync(http, null, id);
        var added = await AllAsync(http);
        Assert.Equal(result.Changed, added.Count);
        var used = added.Single(i => i.Id == CatalogSeed.IdFor(Lavender));
        var edited = added.Single(i => i.Id == CatalogSeed.IdFor(Gold));
        await http.SaveAsync(TestCatalog.Recipe("Мило з лавандою", new RecipeItemDto(used.Id, 10)));
        await http.SaveAsync(edited with { InStock = true });

        (await http.DeleteAsync($"/api/price-refreshes/{id}")).EnsureSuccessStatusCode();

        Assert.Equal(new[] { used.Id, edited.Id }.Order(), (await AllAsync(http)).Select(i => i.Id).Order());
        Assert.Equal(2, await factory.WithDbAsync(db => db.Ingredients.IgnoreQueryFilters().CountAsync()));

        // The ones that went are new again: the next refresh adds them.
        var again = await RefreshAsync(http);
        Assert.Equal(result.Changed - 2, again.Changed);
    }

    [Fact]
    public async Task When_the_sites_are_listed_Then_the_date_is_the_oldest_read_of_the_packs_still_on_the_site()
    {
        await using var factory = new ApiFactory();
        var http = factory.CreateClient();
        Assert.Equal([new SiteDto(Site, null)], await http.GetFromJsonAsync<List<SiteDto>>("/api/sites"));
        var older = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
        var oldest = await http.SaveAsync(Base("Стара", new PackDto(Guid.CreateVersion7(), 1000, 330, true, new PackSourceDto(Site, Crystal, older))));
        await http.SaveAsync(Base("Нова", SitePack(1000, 330, Crystal, chosen: true)));
        await http.SaveAsync(Base("Зникла", new PackDto(Guid.CreateVersion7(), 1000, 330, true,
            new PackSourceDto(Site, Crystal, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), Gone: true))));

        Assert.Equal([new SiteDto(Site, older)], await http.GetFromJsonAsync<List<SiteDto>>("/api/sites"));

        await RefreshAsync(http, oldest.Id); // one ingredient does not make the whole site look fresh
        var after = (await http.GetFromJsonAsync<List<SiteDto>>("/api/sites"))!.Single();
        Assert.Equal(Old, after.RefreshedAt);
    }
}
