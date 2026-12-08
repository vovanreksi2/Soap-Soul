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
            PriceRefreshDto result;
            try
            {
                result = await sites.RefreshPricesAsync(id, ingredientId);
                await catalog.ReloadLoadedAsync();
            }
            catch (Exception) // offline or a server error: the refresh did nothing the person could undo
            {
                toasts.Show("Не вдалося оновити ціни", ToastKind.Error);
                return;
            }

            foreach (var site in result.Failed) toasts.Show($"Не вдалося оновити: {site}", ToastKind.Error);
            if (result.Changed > 0) toasts.Show($"Оновлено ціни: {result.Changed}", ToastKind.Ok, new ToastAction("Повернути", () => UndoAsync(id)));
            else if (result.Failed.Count == 0) toasts.Show("Ціни без змін", ToastKind.Info);
        }
        finally
        {
            Running = false;
            Changed?.Invoke();
        }
    }

    private async Task UndoAsync(Guid id)
    {
        try
        {
            if (await sites.UndoPriceRefreshAsync(id))
            {
                await catalog.ReloadLoadedAsync();
                return;
            }
        }
        catch (Exception) // runs from a toast: report, never throw
        {
        }
        toasts.Show("Не вдалося повернути", ToastKind.Error);
    }
}
