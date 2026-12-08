using System.Net;
using System.Net.Http.Json;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Tests;

/// <summary>The settings shared by every device.</summary>
public class SettingsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<SettingsDto> GetAsync() => (await _http.GetFromJsonAsync<SettingsDto>("/api/settings"))!;

    [Fact]
    public async Task When_nothing_was_set_Then_the_hourly_rate_is_zero()
    {
        var settings = await GetAsync();

        Assert.NotNull(settings.Version);
        Assert.True(settings.HourlyRate >= 0);
    }

    [Fact]
    public async Task When_the_rate_is_saved_Then_it_is_returned_with_a_new_version_and_a_stale_save_conflicts()
    {
        var before = await GetAsync();

        var res = await _http.PutAsJsonAsync("/api/settings", before with { HourlyRate = 150.5m });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var saved = (await res.Content.ReadFromJsonAsync<SettingsDto>())!;

        Assert.Equal(150.5m, saved.HourlyRate);
        Assert.NotEqual(before.Version, saved.Version);
        Assert.Equal(150.5m, (await GetAsync()).HourlyRate);

        var stale = await _http.PutAsJsonAsync("/api/settings", before with { HourlyRate = 10 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(150.5m, (await stale.Content.ReadFromJsonAsync<SettingsDto>())!.HourlyRate);

        await _http.PutAsJsonAsync("/api/settings", saved with { HourlyRate = 0 });
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100001)]
    public async Task When_the_rate_is_out_of_range_Then_it_is_rejected(int rate)
    {
        var res = await _http.PutAsJsonAsync("/api/settings", (await GetAsync()) with { HourlyRate = rate });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
