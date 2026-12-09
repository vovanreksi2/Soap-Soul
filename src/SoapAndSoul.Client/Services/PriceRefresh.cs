using SoapAndSoul.Client.State;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// «Оновити ціни» / «Оновити»: starts a refresh, reloads what it changed and tells the result in one toast. Lives as long as the
/// app, so «Повернути» still works after the sheet that started the refresh is closed.
/// </summary>
public sealed class PriceRefresh(ISiteStore sites, CatalogState catalog, ToastService toasts)
{
    public bool Running { get; private set; }

    public event Action? Changed;

    /// <summary>Reads every site, or only the sites of <paramref name="ingredientId"/> (a single ingredient adds no new products).</summary>
    public async Task RefreshAsync(Guid? ingredientId = null)
    {
        if (Running) return; // one at a time: a double tap refreshes once
        Running = true;
        Changed?.Invoke();
        try
        {
            var id = Guid.CreateVersion7();
            var result = await StartAsync(id, ingredientId);
            if (result is null)
            {
                toasts.Show("Не вдалося оновити ціни", ToastKind.Error); // offline or a server error: nothing the person could undo
                return;
            }

            // The refresh is done on the server: a failed reload must not hide the result (and «Повернути»).
            try { await catalog.ReloadLoadedAsync(); }
            catch (Exception) { }

            if (result.Conflict) toasts.Show("Не вдалося оновити ціни", ToastKind.Error);
            foreach (var site in result.Failed) toasts.Show($"Не вдалося оновити: {site}", ToastKind.Error);
            if (result.Changed > 0) toasts.Show($"Оновлено ціни: {result.Changed}", ToastKind.Ok, new ToastAction("Повернути", () => UndoAsync(id)));
            else if (result.Failed.Count == 0 && !result.Conflict) toasts.Show("Ціни без змін", ToastKind.Info);
        }
        finally
        {
            Running = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Asks for the refresh; after a timeout or a network error asks once more with the same id (the server answers with the stored
    /// result of the first request, or waits for it). Null when it still fails.
    /// </summary>
    private async Task<PriceRefreshDto?> StartAsync(Guid id, Guid? ingredientId)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await sites.RefreshPricesAsync(id, ingredientId);
            }
            catch (Exception) when (attempt < 2)
            {
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    private async Task UndoAsync(Guid id)
    {
        var restored = false;
        try { restored = await sites.UndoPriceRefreshAsync(id); }
        catch (Exception) { } // runs from a toast: report, never throw
        if (!restored)
        {
            toasts.Show("Не вдалося повернути ціни", ToastKind.Error);
            return;
        }
        try { await catalog.ReloadLoadedAsync(); }
        catch (Exception) { }
    }
}
