using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using SoapAndSoul.Api.Sites;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Api.Tests;

/// <summary>
/// The aromasoap.com.ua reader on the fixture pages. The expected values in <c>Fixtures/aromasoap/expected.json</c> and the
/// inline data were produced by running the Python scraper this reader replaces (<c>tools/aromasoap/scrape.py</c>, with its
/// <c>fetch</c> patched to read the same fixtures) before it was deleted, so the port is checked against the original.
/// </summary>
public class AromasoapReaderTests
{
    private static readonly string[] Listings = ["molds.html", "soap-bases.html", "pigments.html", "fragrances.html", "extracts.html"];
    private static readonly Lazy<JsonElement> Expected = new(() =>
        JsonDocument.Parse(File.ReadAllText(FakeSite.FixturePath("expected.json"))).RootElement);

    private static readonly JsonSerializerOptions EntryOptions =
        new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static AromasoapReader Reader(FakeSite site) => new(new HttpClient(site) { BaseAddress = new Uri(AromasoapReader.BaseUrl) });

    private static Task<IReadOnlyList<SiteProduct>> ReadAsync(FakeSite site, Func<string, bool>? isNew = null, ISet<string>? noExtraInfo = null) =>
        Reader(site).ReadAsync(isNew ?? (_ => true), noExtraInfo ?? new HashSet<string>(), CancellationToken.None);

    [Theory]
    [InlineData("molds.html")]
    [InlineData("soap-bases.html")]
    [InlineData("pigments.html")]
    [InlineData("fragrances.html")]
    [InlineData("extracts.html")]
    public void When_a_listing_is_parsed_Then_it_equals_what_the_python_scraper_read(string file)
    {
        var expected = Expected.Value.GetProperty("listings").GetProperty(file).EnumerateArray().ToList();

        var cards = AromasoapReader.ParseListing(FakeSite.Fixture(file));

        Assert.Equal(expected.Count, cards.Count);
        foreach (var (card, want) in cards.Zip(expected))
        {
            Assert.Equal(want.GetProperty("id").GetInt32(), card.Id);
            Assert.Equal(want.GetProperty("name").GetString(), card.Name);
            Assert.Equal(want.GetProperty("url").GetString(), card.Url);
            Assert.Equal(want.GetProperty("image").GetString(), card.Image);
            Assert.Equal(
                want.GetProperty("variants").EnumerateArray().Select(v => (v[0].GetString()!, v[1].GetDecimal())),
                card.Variants.Select(v => (v.Label, v.Price)));
        }
    }

    [Fact]
    public async Task When_the_fixture_site_is_read_Then_every_product_equals_the_python_entry_and_the_rest_are_left_out()
    {
        var products = await ReadAsync(new FakeSite());

        var checkedEntries = 0;
        foreach (var file in Listings)
            foreach (var item in Expected.Value.GetProperty("entries").GetProperty(file).EnumerateArray())
            {
                var url = item.GetProperty("url").GetString()!;
                var product = products.SingleOrDefault(p => p.Url == url);
                // The scraper's main loop dropped an entry without a price too.
                if (item.GetProperty("entry").ValueKind == JsonValueKind.Null || item.GetProperty("entry").GetProperty("purchasePrice").GetDecimal() <= 0)
                {
                    Assert.Null(product);
                    continue;
                }
                Assert.NotNull(product);
                // The scraper's entry in the unit its category allows now, as the catalog seed converts it (#77: CO2 extracts in ml).
                var e = CatalogSeed.InAllowedUnit(item.GetProperty("entry").Deserialize<CatalogSeed.Entry>(EntryOptions)!);
                Assert.Equal(e.Name, product.Name);
                Assert.Equal(e.Category, product.Category);
                Assert.Equal(e.Unit, product.Unit);
                Assert.Equal(e.TypicalAmount, product.TypicalAmount);
                Assert.Equal(e.UsesPerItem, product.UsesPerItem);
                Assert.Equal(e.PhotoUrl, product.PhotoUrl);
                Assert.Equal(e.Capacity, product.Capacity);
                Assert.Equal(e.PurchaseQuantity, product.ChosenQuantity);
                Assert.Equal(e.PurchasePrice, product.Packs.Single(p => p.Quantity == product.ChosenQuantity).Price);
                Assert.Equal(e.Color, NameColors.For(product.Category, product.Name));
                checkedEntries++;
            }
        Assert.Equal(products.Count, checkedEntries);
        Assert.True(checkedEntries >= 20, "the fixtures cover many products");
    }

    [Fact]
    public async Task When_a_product_has_several_sizes_Then_every_size_is_a_pack_and_the_pick_is_the_scrapers()
    {
        var products = await ReadAsync(new FakeSite());
        SiteProduct Get(string name) => products.Single(p => p.Name == name);

        var crystal = Get("Основа для мила Crystal прозора");
        Assert.Equal([(500m, 180m), (1000m, 330m), (5000m, 1500m)], crystal.Packs.Select(p => (p.Quantity, p.Price)));
        Assert.Equal(1000m, crystal.ChosenQuantity);

        var lavender = Get("Лаванда");
        Assert.Equal([(10m, 85m), (50m, 330m), (1000m, 4500m)], lavender.Packs.Select(p => (p.Quantity, p.Price)));
        Assert.Equal(10m, lavender.ChosenQuantity);

        var gold = Get("Пігмент перламутровий золотий");
        Assert.Equal([(5m, 40m), (10m, 70m)], gold.Packs.Select(p => (p.Quantity, p.Price)));
        Assert.Equal((MeasureUnit.Gram, 5m), (gold.Unit, gold.ChosenQuantity));

        var blue = Get("Рідкий барвник синій");
        Assert.Equal((MeasureUnit.Drop, 10m), (blue.Unit, blue.ChosenQuantity));
        Assert.Equal(MeasureUnit.Drop, Get("Барвник рідкий рожевий").Unit); // liquid by name, sold by weight
        Assert.Equal([(5m, 150m), (10m, 270m)], Get("CO2 екстракт ромашки").Packs.Select(p => (p.Quantity, p.Price)));
        Assert.Equal((MeasureUnit.Milliliter, 0.15m), (Get("CO2 екстракт ромашки").Unit, Get("CO2 екстракт ромашки").TypicalAmount)); // 3 drops
        Assert.Equal(5m, Get("CO2 екстракт ромашки").ChosenQuantity);
        Assert.Equal(MeasureUnit.Milliliter, Get("Екстракт лаванди").Unit);
        Assert.DoesNotContain(products, p => p.Name == "Пігмент зелений"); // the smallest size has no price: not a product to buy
    }

    [Fact]
    public async Task When_a_mold_is_sold_in_a_set_Then_it_has_one_pack_priced_per_piece_from_the_smallest_set()
    {
        var products = await ReadAsync(new FakeSite());

        var plate = products.Single(p => p.Name == "Квіти 50 г форма на пластині");
        var pack = Assert.Single(plate.Packs);
        Assert.Equal((1m, 33m), (pack.Quantity, pack.Price));
        Assert.Equal((50m, 100, MeasureUnit.Piece), (plate.Capacity, plate.UsesPerItem, plate.Unit));
        Assert.Equal(39m, Assert.Single(products.Single(p => p.Name == "Лимон 80г форма пластикова").Packs).Price);
    }

    [Fact]
    public async Task When_molds_are_read_Then_a_product_page_is_fetched_only_for_a_new_mold_without_a_weight_in_its_name()
    {
        var site = new FakeSite();
        var products = await ReadAsync(site);

        var pages = site.Requests.Where(r => !r.EndsWith("page-all.html")).ToList();
        Assert.Equal(3, pages.Count); // the heart, the oval and the wave: not the stamp, the spatula, or molds that name their weight
        Assert.Equal(35m, products.Single(p => p.Name == "Силіконова форма Серце").Capacity); // the upper bound of 30-35
        Assert.Equal(120.5m, products.Single(p => p.Name == "Форма Хвиля").Capacity);
        Assert.DoesNotContain(products, p => p.Name == "Форма Овал"); // a page without a weight: not a catalog mold
        Assert.DoesNotContain(products, p => p.Name.StartsWith("Штамп"));
    }

    [Fact]
    public async Task When_a_mold_is_already_known_Then_its_page_is_not_fetched_and_it_is_kept_without_a_weight()
    {
        var site = new FakeSite();
        var heart = AromasoapReader.ParseListing(FakeSite.Fixture("molds.html")).Single(c => c.Id == 4).Url;

        var products = await ReadAsync(site, isNew: url => url != heart);

        Assert.DoesNotContain(site.Requests, r => r == heart);
        Assert.Null(products.Single(p => p.Url == heart).Capacity);
    }

    [Fact]
    public async Task When_many_new_molds_need_a_page_Then_at_most_the_limit_is_fetched_per_read()
    {
        var cards = string.Concat(Enumerable.Range(1, AromasoapReader.MaxProductPages + 5).Select(i =>
            $"""<div class="preview fn_product"><a class="product_name" data-product="{900 + i}" href="/ua/m/{i}.html">Форма {i}</a><input id="variant_{i}" data-price="50.00"><div class="var_label_title">1шт</div><!-- Я ТУТ БУВ --></div>"""));
        var site = new FakeSite().Page(FakeSite.CategoryUrl("silikonovye-formochki"), cards);
        for (var i = 1; i <= AromasoapReader.MaxProductPages + 5; i++)
            site.Page($"{AromasoapReader.BaseUrl}ua/m/{i}.html", "<div>Опис</div><p>Вага мила 40 г</p>");

        var products = await ReadAsync(site);

        Assert.Equal(AromasoapReader.MaxProductPages, site.Requests.Count(r => r.Contains("/ua/m/")));
        Assert.Equal(AromasoapReader.MaxProductPages, products.Count(p => p.Category == CategoryKey.Mold));
    }

    [Fact]
    public async Task When_a_product_page_is_not_on_the_site_Then_it_is_neither_fetched_nor_returned()
    {
        var card = """<div class="preview fn_product"><a class="product_name" data-product="77" href="http://evil.example/x.html">Форма 40 г</a><input id="variant_77" data-price="50.00"><div class="var_label_title">1шт</div></div>""";
        var site = new FakeSite().Page(FakeSite.CategoryUrl("silikonovye-formochki"), card);

        var products = await ReadAsync(site);

        // The address is the base address plus the href, so a foreign href is a path on the site; a malformed one is dropped.
        Assert.DoesNotContain(site.Requests, r => r.Contains("evil.example"));
        Assert.All(products.Where(p => p.Category == CategoryKey.Mold), p => Assert.StartsWith(AromasoapReader.BaseUrl, p.Url));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task When_a_category_page_does_not_answer_with_a_page_Then_the_read_fails(HttpStatusCode status)
    {
        var site = new FakeSite().Status(FakeSite.CategoryUrl("ekstrakty"), status);

        await Assert.ThrowsAsync<HttpRequestException>(() => ReadAsync(site));
    }

    [Fact]
    public async Task When_a_category_page_has_no_products_Then_the_read_fails()
    {
        var site = new FakeSite().Page(FakeSite.CategoryUrl("osnova-dlya-myla"), "<html><body>Технічні роботи</body></html>");

        await Assert.ThrowsAsync<HttpRequestException>(() => ReadAsync(site));
    }

    [Fact]
    public async Task When_a_product_page_times_out_or_its_parsing_times_out_Then_only_that_mold_is_left_out()
    {
        var site = new FakeSite();
        var molds = AromasoapReader.ParseListing(FakeSite.Fixture("molds.html"));
        var heart = molds.Single(c => c.Id == 4).Url;
        var oval = molds.Single(c => c.Name == "Форма Овал").Url;
        site.Throw(heart, () => new TaskCanceledException("timeout"));
        site.Throw(oval, () => new RegexMatchTimeoutException());

        var products = await ReadAsync(site);

        Assert.DoesNotContain(products, p => p.Url == heart || p.Url == oval);
        Assert.Contains(products, p => p.Name == "Форма Хвиля");
    }

    [Fact]
    public async Task When_the_read_itself_is_cancelled_Then_a_product_page_does_not_hide_it()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Reader(new FakeSite()).ReadAsync(_ => true, new HashSet<string>(), cts.Token));
    }

    [Fact]
    public async Task When_a_page_gave_no_weight_Then_it_is_remembered_and_the_budget_goes_to_other_molds()
    {
        var count = AromasoapReader.MaxProductPages + 5;
        var cards = string.Concat(Enumerable.Range(1, count).Select(i =>
            $"""<div class="preview fn_product"><a class="product_name" data-product="{900 + i}" href="/ua/m/{i}.html">Форма {i}</a><input id="variant_{i}" data-price="50.00"><div class="var_label_title">1шт</div><!-- Я ТУТ БУВ --></div>"""));
        var site = new FakeSite().Page(FakeSite.CategoryUrl("silikonovye-formochki"), cards);
        for (var i = 1; i <= count; i++)
            site.Page($"{AromasoapReader.BaseUrl}ua/m/{i}.html", i <= AromasoapReader.MaxProductPages ? "<div>Опис</div><p>Без ваги</p>" : "<div>Опис</div><p>Вага мила 40 г</p>");
        var remembered = new HashSet<string>();

        var first = await ReadAsync(site, noExtraInfo: remembered);
        site.Reset().Page(FakeSite.CategoryUrl("silikonovye-formochki"), cards);
        for (var i = 1; i <= count; i++)
            site.Page($"{AromasoapReader.BaseUrl}ua/m/{i}.html", i <= AromasoapReader.MaxProductPages ? "<div>Опис</div><p>Без ваги</p>" : "<div>Опис</div><p>Вага мила 40 г</p>");
        var second = await ReadAsync(site, noExtraInfo: remembered);

        Assert.Equal(AromasoapReader.MaxProductPages, remembered.Count);
        Assert.DoesNotContain(first, p => p.Category == CategoryKey.Mold);
        var pages = site.Requests.Where(r => r.Contains("/ua/m/")).Select(r => int.Parse(r.Split('/')[^1].Replace(".html", ""))).ToList();
        Assert.Equal(Enumerable.Range(AromasoapReader.MaxProductPages + 1, 5), pages.Order()); // the 20 that gave nothing are not asked again
        Assert.Equal(5, second.Count(p => p.Category == CategoryKey.Mold));
    }

    [Fact]
    public async Task When_a_product_page_fails_Then_only_that_mold_is_left_out()
    {
        var site = new FakeSite();
        var heart = AromasoapReader.ParseListing(FakeSite.Fixture("molds.html")).Single(c => c.Id == 4).Url;
        site.Status(heart, HttpStatusCode.InternalServerError);

        var products = await ReadAsync(site);

        Assert.DoesNotContain(products, p => p.Url == heart);
        Assert.Contains(products, p => p.Name == "Форма Хвиля");
    }

    [Theory]
    [InlineData("10мл", 10.0, "ml", 1)]
    [InlineData("1 кг", 1000.0, "g", 1)]
    [InlineData("1 літр", 1000.0, "ml", 1)]
    [InlineData("6шт на пластині", null, null, 6)]
    [InlineData("0,5 л", 500.0, "ml", 1)]
    [InlineData("30-35г", 35.0, "g", 1)]
    [InlineData("", null, null, 1)]
    [InlineData("Запашка 50 мл", 50.0, "ml", 1)]
    [InlineData("2,5кг", 2500.0, "g", 1)]
    [InlineData("100 гр", 100.0, "g", 1)]
    [InlineData("Лимон 80г форма", 80.0, "g", 1)]
    [InlineData("3 літри", 3000.0, "ml", 1)]
    [InlineData("1шт", null, null, 1)]
    [InlineData("12 грамів", null, null, 1)]
    public void When_a_size_is_read_Then_it_equals_the_scrapers(string text, double? amount, string? unit, int pieces) =>
        Assert.Equal(((decimal?)amount, unit, pieces), (AromasoapReader.Size(text).Amount, AromasoapReader.Size(text).Unit, AromasoapReader.Size(text).Pieces));

    [Theory]
    [InlineData("Вага мила 30-35г, зручна", 35.0)]
    [InlineData("Вага виробу 100 г", 100.0)]
    [InlineData("об'єм форми  120,5 мл", 120.5)]
    [InlineData("Маса мила 45 г", 45.0)]
    [InlineData("форма на 70 г", 70.0)]
    [InlineData("нічого", null)]
    [InlineData("Вага мила 0 г", null)]
    [InlineData("вагою до 90 г", 90.0)]
    public void When_a_capacity_is_read_Then_it_equals_the_scrapers(string text, double? expected) =>
        Assert.Equal((decimal?)expected, AromasoapReader.Capacity(text));

    [Theory]
    [InlineData("Манго , ...", "Манго")]
    [InlineData("Лаванда запашка (ароматизатор)", "Лаванда")]
    [InlineData("  Ванільний   пудинг ...", "Ванільний пудинг")]
    [InlineData("Назва", "Назва")]
    [InlineData("Вишня, ..., ...", "Вишня, ...")]
    public void When_a_name_is_cleaned_Then_it_equals_the_scrapers(string name, string expected) =>
        Assert.Equal(expected, AromasoapReader.Clean(name));

    [Theory]
    [InlineData("mold-4.html", " Опис Форма для мила \"Серце\". Вага мила 30-35г, зручна для подарунка. ")]
    [InlineData("mold-12.html", " Опис Форма має об'єм 120,5 мл. Підходить для мила. ")]
    [InlineData("mold-6.html", " Опис Красива форма без вказаної ваги. ")]
    public void When_a_product_page_is_reduced_Then_it_is_the_description_the_scraper_kept(string file, string expected) =>
        Assert.Equal(expected, AromasoapReader.Description(FakeSite.Fixture(file)));

    [Theory]
    [InlineData(CategoryKey.Pigment, "Пігмент перламутровий золотий", "#C9A64A")]
    [InlineData(CategoryKey.Pigment, "Пігмент чорний & блиск", null)]
    [InlineData(CategoryKey.Pigment, "Рідкий барвник синій", "#5B78D8")]
    [InlineData(CategoryKey.Pigment, "Барвник біло-бузковий", "#B49BE6")]
    [InlineData(CategoryKey.Pigment, "Помаранчево-червоний", "#D9665B")]
    [InlineData(CategoryKey.Pigment, "Кава з молоком", null)]
    [InlineData(CategoryKey.Pigment, "Perlamutr cream", "#F3EAD9")]
    [InlineData(CategoryKey.Pigment, "Light purple mica", "#B49BE6")]
    [InlineData(CategoryKey.SoapBase, "Основа Мед", null)]
    [InlineData(CategoryKey.SoapBase, "Основа чорна", null)]
    [InlineData(CategoryKey.SoapBase, "Основа прозора", null)]
    [InlineData(CategoryKey.Extract, "Екстракт лаванди", "#B49BE6")]
    [InlineData(CategoryKey.Extract, "Екстракт чайного дерева", null)]
    [InlineData(CategoryKey.Extract, "Алое вера", "#7FAE6A")]
    [InlineData(CategoryKey.Fragrance, "Червона вишня", null)]
    [InlineData(CategoryKey.Mold, "Біла форма", null)]
    public void When_a_name_is_coloured_Then_it_equals_the_scrapers_rules(CategoryKey category, string name, string? expected) =>
        Assert.Equal(expected, NameColors.For(category, name));

    [Fact]
    public void When_the_seed_catalog_is_coloured_Then_every_colour_is_what_the_rules_give()
    {
        Assert.All(CatalogSeed.Entries, e => Assert.Equal(e.Color, NameColors.For(e.Category, e.Name)));
        Assert.Contains(CatalogSeed.Entries, e => e.Color is not null);
    }
}
