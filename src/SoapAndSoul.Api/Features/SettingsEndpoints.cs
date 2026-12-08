using SoapAndSoul.Api.Services;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Features;

public static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/settings");
        g.MapGet("", async (SettingsService settings, CancellationToken ct) => Results.Ok(await settings.GetAsync(ct)));
        g.MapPut("", Save);
    }

    /// <summary>Saves the settings; a stale <c>Version</c> answers 409 with the current copy.</summary>
    private static async Task<IResult> Save(SettingsDto dto, SettingsService settings, CancellationToken ct) =>
        (await settings.SaveAsync(dto, ct)).ToResult(_ => "/api/settings");
}
