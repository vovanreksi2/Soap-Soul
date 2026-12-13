using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Text;

namespace SoapAndSoul.Domain.Tests;

public class TextTests
{
    [Theory]
    [InlineData("лаванда", "Лавандове мило", true)]
    [InlineData("лавнда", "Лавандове мило", true)]   // one typo
    [InlineData("кава", "Кавовий брусок-скраб", true)]
    [InlineData("жасмин", "Лавандове мило", false)]
    [InlineData("", "anything", true)]
    public void When_searching_fuzzily_Then_the_query_matches_as_expected(string query, string text, bool expected) =>
        Assert.Equal(expected, FuzzyMatcher.Matches(query, text));

    [Theory]
    [InlineData(0.184, "0,18")]
    [InlineData(4.5, "4,5")]
    [InlineData(156.4, "156")]
    [InlineData(1234, "1 234")]
    public void When_numbers_are_formatted_Then_the_ukrainian_format_is_used(double value, string expected) =>
        Assert.Equal(expected, Formatting.Number((decimal)value));

    [Theory]
    [InlineData(1200, CosmeticLine.Soap, "1,2 кг")]
    [InlineData(12600, CosmeticLine.Soap, "12,6 кг")]
    [InlineData(156.4, CosmeticLine.Soap, "156,4 г")]
    [InlineData(1500, CosmeticLine.Perfume, "1,5 л")]
    public void When_a_batch_weight_is_large_Then_it_switches_to_kilograms_and_keeps_a_decimal(double value, CosmeticLine line, string expected) =>
        Assert.Equal(expected, Formatting.Weight((decimal)value, line));

    [Fact]
    public void When_ukrainian_words_are_sorted_Then_they_follow_the_alphabet()
    {
        string[] names = ["Їжак", "Яблуко", "Ірис", "Ґудзик", "Гарбуз", "Євкаліпт", "Жасмин"];
        var sorted = names.OrderBy(n => n, UkrainianComparer.Instance).ToArray();
        Assert.Equal(["Гарбуз", "Ґудзик", "Євкаліпт", "Жасмин", "Ірис", "Їжак", "Яблуко"], sorted);
    }

    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Helsinki"); // same rules as Kyiv

    [Theory]
    [InlineData("2026-03-10T09:00:00+02:00", "сьогодні")]
    [InlineData("2026-03-09T23:50:00+02:00", "вчора")]      // ten minutes before midnight is yesterday
    [InlineData("2026-03-09T21:30:00+00:00", "вчора")]      // 23:30 local
    [InlineData("2026-03-09T22:30:00+00:00", "сьогодні")]   // 00:30 local
    [InlineData("2026-03-05T12:00:00+02:00", "5 дн. тому")]
    [InlineData("2026-03-11T08:00:00+02:00", "сьогодні")]   // a clock slightly ahead is not "in the future"
    public void When_days_ago_are_counted_Then_local_calendar_days_are_used(string at, string expected) =>
        Assert.Equal(expected, Formatting.DaysAgo(DateTimeOffset.Parse(at), DateTimeOffset.Parse("2026-03-10T00:10:00+02:00"), Kyiv));

    [Fact]
    public void When_days_ago_are_counted_Then_the_offset_of_that_day_is_used()
    {
        // Clocks go back at 04:00 on 25 October: 00:30 that night was still summer time (+03:00).
        var justAfterMidnight = DateTimeOffset.Parse("2026-10-25T00:30:00+03:00");

        Assert.Equal("сьогодні", Formatting.DaysAgo(justAfterMidnight, DateTimeOffset.Parse("2026-10-25T12:00:00+02:00"), Kyiv));
    }

    [Theory]
    [InlineData(0, "0 рецептів")]
    [InlineData(1, "1 рецепт")]
    [InlineData(2, "2 рецепти")]
    [InlineData(4, "4 рецепти")]
    [InlineData(5, "5 рецептів")]
    [InlineData(11, "11 рецептів")]
    [InlineData(12, "12 рецептів")]
    [InlineData(21, "21 рецепт")]
    [InlineData(22, "22 рецепти")]
    [InlineData(25, "25 рецептів")]
    [InlineData(101, "101 рецепт")]
    [InlineData(112, "112 рецептів")]
    public void When_recipes_are_counted_Then_the_word_agrees_with_the_number(int count, string expected) =>
        Assert.Equal(expected, Formatting.Recipes(count));

    [Theory]
    [InlineData(0, "0 інгредієнтів")]
    [InlineData(1, "1 інгредієнт")]
    [InlineData(3, "3 інгредієнти")]
    [InlineData(5, "5 інгредієнтів")]
    [InlineData(11, "11 інгредієнтів")]
    [InlineData(14, "14 інгредієнтів")]
    [InlineData(21, "21 інгредієнт")]
    [InlineData(22, "22 інгредієнти")]
    [InlineData(112, "112 інгредієнтів")]
    public void When_ingredients_are_counted_Then_the_word_agrees_with_the_number(int count, string expected) =>
        Assert.Equal(expected, Formatting.Ingredients(count));

    [Theory]
    [InlineData(1, "для 1 рецепта")]
    [InlineData(2, "для 2 рецептів")]
    [InlineData(5, "для 5 рецептів")]
    [InlineData(11, "для 11 рецептів")]
    [InlineData(21, "для 21 рецепта")]
    [InlineData(22, "для 22 рецептів")]
    [InlineData(111, "для 111 рецептів")]
    public void When_recipes_that_need_an_ingredient_are_counted_Then_the_genitive_agrees_with_the_number(int count, string expected) =>
        Assert.Equal(expected, Formatting.ForRecipes(count));

    [Fact]
    public void When_a_pack_is_bought_Then_it_reads_quantity_for_price()
    {
        Assert.Equal("10 мл за 120 грн", Formatting.Purchase(new(Guid.NewGuid(), 10, 120, true), MeasureUnit.Milliliter));
        Assert.Equal("10 мл за 120 грн", Formatting.Purchase(new(Guid.NewGuid(), 10, 120, true), MeasureUnit.Drop));
        Assert.Equal("1 кг за 1\u00A0290 грн", Formatting.Purchase(new(Guid.NewGuid(), 1000, 1290, true), MeasureUnit.Gram));
    }

    private static PackDto Pack(decimal qty, decimal price = 100, PackSourceDto? source = null) => new(Guid.NewGuid(), qty, price, true, source);

    [Theory]
    [InlineData(50, MeasureUnit.Milliliter, "50 мл")]
    [InlineData(50, MeasureUnit.Drop, "50 мл")]          // drops are bought in millilitres
    [InlineData(1000, MeasureUnit.Gram, "1 кг")]
    [InlineData(500, MeasureUnit.Gram, "500 г")]
    [InlineData(2500, MeasureUnit.Milliliter, "2,5 л")]
    [InlineData(1, MeasureUnit.Piece, "1 шт")]
    [InlineData(12, MeasureUnit.Piece, "12 шт")]
    public void When_a_pack_is_shown_Then_its_size_is_in_the_purchase_unit(decimal quantity, MeasureUnit unit, string expected) =>
        Assert.Equal(expected, Formatting.PackQuantity(quantity, unit));

    [Fact]
    public void When_a_shopping_row_names_a_pack_Then_a_single_piece_adds_nothing()
    {
        Assert.Equal("50 мл", Formatting.PackSuffix(Pack(50), MeasureUnit.Drop));
        Assert.Equal("12 шт", Formatting.PackSuffix(Pack(12), MeasureUnit.Piece));
        Assert.Null(Formatting.PackSuffix(Pack(1), MeasureUnit.Piece));
    }

    [Fact]
    public void When_a_pack_has_a_source_Then_the_grey_line_says_how_old_it_is_or_that_it_is_gone()
    {
        var now = DateTimeOffset.Parse("2026-03-10T12:00:00+02:00");
        PackSourceDto Src(int daysAgo, bool gone = false) => new("aromasoap.com.ua", "https://www.aromasoap.com.ua/x", now.AddDays(-daysAgo), gone);

        Assert.Equal("оновлено вчора", Formatting.PackSourceStatus(Src(1), now, Kyiv));
        Assert.Equal("оновлено 5 дн. тому", Formatting.PackSourceStatus(Src(5), now, Kyiv));
        Assert.Equal("немає на сайті", Formatting.PackSourceStatus(Src(5, gone: true), now, Kyiv));
    }

    [Fact]
    public void When_a_site_read_is_described_Then_it_is_the_same_text_as_the_grey_line()
    {
        var now = DateTimeOffset.Parse("2026-03-10T12:00:00+02:00");

        Assert.Equal("оновлено сьогодні", Formatting.Refreshed(now, now, Kyiv));
        Assert.Equal("оновлено 5 дн. тому", Formatting.Refreshed(now.AddDays(-5), now, Kyiv));
    }

    [Fact]
    public void When_the_last_batch_is_described_Then_the_line_words_are_used()
    {
        var now = DateTimeOffset.Parse("2026-03-10T12:00:00+02:00");
        var soap = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 0, 1, null, [],
            LastBatch: new RecipeBatchDto(Guid.NewGuid(), now.AddDays(-5), 6));
        var perfume = soap with { Line = CosmeticLine.Perfume, LastBatch = new RecipeBatchDto(Guid.NewGuid(), now.AddDays(-1), 3) };

        Assert.Equal("Варили 5 дн. тому · 6 шт", Formatting.LastBatch(soap, now, Kyiv));
        Assert.Equal("Змішували вчора · 3 шт", Formatting.LastBatch(perfume, now, Kyiv));
        Assert.Null(Formatting.LastBatch(soap with { LastBatch = null }, now, Kyiv));
    }
}
