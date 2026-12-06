using Microsoft.AspNetCore.Components;
using SoapAndSoul.Client.State;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// Recipe actions offered from more than one screen. Lives as long as the app, so «Повернути» in a toast still
/// works after the page that showed it is gone.
/// </summary>
public sealed class RecipeActions(CatalogState catalog, IRecipeStore store, ToastService toasts, NavigationManager nav)
{
    private const string NewName = "Новий рецепт";
    private const string VariantSuffix = " — варіант";

    private bool _creating;
    private Guid? _justCreated;

    /// <summary>
    /// True once for a recipe this app has just created, so its screen opens the name for typing. The address keeps
    /// <c>?new=true</c> (it survives a reload, for the discard) but returning to it later must not open the name again.
    /// </summary>
    public bool TakeJustCreated(Guid id)
    {
        if (_justCreated != id) return false;
        _justCreated = null;
        return true;
    }

    /// <summary>An empty recipe, opened with the name ready to type.</summary>
    /// <returns>False when it could not be created.</returns>
    public async Task<bool> CreateAsync(CosmeticLine line)
    {
        var recipe = new RecipeDto(Guid.CreateVersion7(), line, NewName, "", 0, 0, 1, null, []);
        if (await catalog.SaveRecipeAsync(recipe) is not SaveResult<RecipeDto>.Saved)
        {
            toasts.Show("Не вдалося створити рецепт", ToastKind.Error);
            return false;
        }
        _justCreated = recipe.Id;
        nav.NavigateTo(Lines.RecipeUrl(line, recipe.Id) + "?new=true");
        return true;
    }

    /// <summary>
    /// A new recipe left as it was created (no name of its own, nothing added or filled in) would only clutter the list, so it is
    /// deleted quietly. A variant has a name and ingredients, so it stays.
    /// </summary>
    /// <param name="draft">What the screen holds, including edits that could not be saved.</param>
    /// <returns>True when it was discarded.</returns>
    public async Task<bool> DiscardIfUntouchedAsync(RecipeDto draft)
    {
        if (!IsUntouched(draft)) return false;
        try
        {
            // Judge the server's copy too: it may have been filled in on another device since this screen loaded it.
            if (await store.GetRecipeAsync(draft.Id) is not { } current || current.Version != draft.Version || !IsUntouched(current))
                return false;
            await catalog.DeleteRecipeAsync(current);
            return true;
        }
        catch (Exception) // offline: it stays in the list, which is harmless
        {
            return false;
        }
    }

    private static bool IsUntouched(RecipeDto r) =>
        (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim() == NewName)
        && r.Items.Count == 0 && string.IsNullOrWhiteSpace(r.Description) && r.PhotoUrl is null && r.LastBatch is null
        && r.Weight == 0 && r.TimeMinutes == 0;

    /// <summary>A draft copy without the photo and the batch history; opens it with the name ready to change.</summary>
    public async Task CreateVariantAsync(RecipeDto source)
    {
        if (_creating) return; // a double tap makes one variant
        _creating = true;
        try { await CreateAsync(source); }
        finally { _creating = false; }
    }

    private async Task CreateAsync(RecipeDto source)
    {
        var name = source.Name.Trim();
        var max = RecipeValidator.MaxNameLength - VariantSuffix.Length;
        if (name.Length > max) name = name[..max].TrimEnd();
        var variant = new RecipeDto(Guid.CreateVersion7(), source.Line, name + VariantSuffix, source.Description,
            source.Weight, source.TimeMinutes, source.NextBatchSize(), PhotoUrl: null,
            [.. source.Items.Where(i => catalog.Ingredient(i.IngredientId) is not null)]);

        if (await catalog.SaveRecipeAsync(variant) is not SaveResult<RecipeDto>.Saved)
        {
            toasts.Show("Не вдалося створити варіант", ToastKind.Error);
            return;
        }
        toasts.Show("Створено варіант");
        _justCreated = variant.Id;
        nav.NavigateTo(Lines.RecipeUrl(variant.Line, variant.Id) + "?new=true");
    }

    /// <summary>Deletes at once; the toast offers to bring the recipe back.</summary>
    /// <returns>False when it could not be deleted (the recipe stays).</returns>
    public async Task<bool> DeleteAsync(RecipeDto recipe)
    {
        // Name it as the list knows it: an edit that could not be saved (e.g. a blank name) is not what undo restores.
        var name = catalog.Recipe(recipe.Line, recipe.Id)?.Name is { Length: > 0 } saved ? saved : recipe.Name;
        if (string.IsNullOrWhiteSpace(name)) name = "Без назви";
        try
        {
            await catalog.DeleteRecipeAsync(recipe);
        }
        catch (Exception) // offline, timeout: the recipe stays in the list
        {
            toasts.Show("Не вдалося видалити", ToastKind.Error);
            return false;
        }
        toasts.Show($"„{name}“ видалено", ToastKind.Deleted, new ToastAction("Повернути", () => RestoreAsync(recipe)));
        return true;
    }

    private async Task RestoreAsync(RecipeDto recipe)
    {
        try
        {
            if (await catalog.RestoreRecipeAsync(recipe) is not null) return;
        }
        catch (Exception) // runs from a toast, after the page may be gone: report, never throw
        {
        }
        toasts.Show("Не вдалося повернути рецепт", ToastKind.Error);
    }
}
