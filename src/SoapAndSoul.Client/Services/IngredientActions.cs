using SoapAndSoul.Client.State;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// Ingredient actions offered from more than one screen (the recipe screen and «Комора»). Lives as long as the app, so
/// «Повернути» in a toast still works after the page that showed it is gone.
/// </summary>
public sealed class IngredientActions(CatalogState catalog, ToastService toasts)
{
    /// <summary>«Збережено: …» after the form saved an existing ingredient, with «Повернути» for the values it had before.</summary>
    /// <param name="previous">The copy the form saved over (null when it is not known).</param>
    public void Saved(IngredientDto saved, IngredientDto? previous)
    {
        if (previous is null) toasts.Show($"Збережено: {saved.Name}");
        else toasts.Show($"Збережено: {saved.Name}", ToastKind.Ok, RestoreValuesAction(previous, saved));
    }

    /// <summary>Saves the values the ingredient had before the edit. Does not depend on the screen.</summary>
    private ToastAction RestoreValuesAction(IngredientDto previous, IngredientDto saved) => new("Повернути", async () =>
    {
        try
        {
            if (await catalog.SaveIngredientAsync(previous with { Version = saved.Version }) is SaveResult<IngredientDto>.Saved) return;
        }
        catch (Exception) // runs from a toast: report, never throw
        {
        }
        toasts.Show("Не вдалося повернути інгредієнт", ToastKind.Error);
    });

    /// <summary>Deletes the ingredient (a soft delete that hides it from recipes); the toast brings it back.</summary>
    /// <returns>False when it could not be deleted (it stays).</returns>
    public async Task<bool> DeleteAsync(IngredientDto ingredient)
    {
        try
        {
            await catalog.DeleteIngredientAsync(ingredient);
        }
        catch (HttpRequestException)
        {
            toasts.Show("Не вдалося видалити", ToastKind.Error);
            return false;
        }
        toasts.Show($"Видалено: {ingredient.Name}", ToastKind.Deleted, new ToastAction("Повернути", async () =>
        {
            try
            {
                if (await catalog.RestoreIngredientAsync(ingredient)) return;
            }
            catch (Exception) // runs from a toast: report, never throw
            {
            }
            toasts.Show("Не вдалося повернути інгредієнт", ToastKind.Error);
        }));
        return true;
    }

    /// <summary>
    /// The stock mark: moves the ingredient to <paramref name="state"/> with a toast and «Повернути», which brings back the state it
    /// had: «Закінчилось: …» (from «В наявності»), «Куплено: …» (to «В наявності»), «Треба замовити: …» (from «Можна замовити»),
    /// «Прибрано: …» (to «Можна замовити»).
    /// </summary>
    /// <returns>False when it could not be saved.</returns>
    public async Task<bool> SetStockAsync(IngredientDto ingredient, StockState state)
    {
        var before = Stock.Of(catalog.Ingredient(ingredient.Id) ?? ingredient);
        if (!await SaveStockAsync(ingredient, state))
        {
            toasts.Show("Не вдалося зберегти", ToastKind.Error);
            return false;
        }
        var what = state switch
        {
            StockState.InStock => "Куплено",
            StockState.Orderable => "Прибрано",
            _ => before == StockState.InStock ? "Закінчилось" : "Треба замовити",
        };
        toasts.Show($"{what}: {ingredient.Name}", ToastKind.Ok, new ToastAction("Повернути", async () =>
        {
            if (!await SaveStockAsync(ingredient, before)) toasts.Show("Не вдалося повернути інгредієнт", ToastKind.Error);
        }));
        return true;
    }

    private async Task<bool> SaveStockAsync(IngredientDto ingredient, StockState state)
    {
        try { return await catalog.SetStockAsync(ingredient, state); }
        catch (Exception) // offline: report, never throw (this also runs from a toast)
        {
            return false;
        }
    }
}
