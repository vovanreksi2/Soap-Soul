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
