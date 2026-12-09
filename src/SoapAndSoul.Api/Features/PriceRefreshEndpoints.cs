using SoapAndSoul.Api.Services;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Features;

/// <summary>«Ціни з сайтів»: the sites, starting a refresh and taking it back. Anyone can start one (the API has no authentication).</summary>
public static class PriceRefreshEndpoints
{
    public static void MapPriceRefreshEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/sites", async (PriceRefreshService refresh, CancellationToken ct) => Results.Ok(await refresh.SitesAsync(ct)));

        var g = api.MapGroup("/price-refreshes");
        g.MapPut("/{id:guid}", Refresh);
        g.MapDelete("/{id:guid}", Undo);
    }

    /// <summary>Reads the sites and applies them; the client makes up the id, so repeating the request returns the same answer.</summary>
    private static async Task<IResult> Refresh(Guid id, PriceRefreshRequest? request, PriceRefreshService refresh, CancellationToken ct) =>
        (await refresh.RefreshAsync(id, request?.IngredientId, ct)).ToResult(_ => $"/api/price-refreshes/{id}");

    /// <summary>
    /// Takes the refresh back: 204, 409 when nothing could be restored (everything was saved or used since), 404 when the
    /// refresh is unknown (expired or the app restarted).
    /// </summary>
    private static async Task<IResult> Undo(Guid id, PriceRefreshService refresh, CancellationToken ct) =>
        await refresh.UndoAsync(id, ct) switch
        {
            null => Results.NotFound(),
            0 => Results.Conflict(),
            _ => Results.NoContent(),
        };
}
