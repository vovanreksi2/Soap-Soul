using Microsoft.AspNetCore.Components;
using SoapAndSoul.Client.State;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// Recipe actions offered from more than one screen. Lives as long as the app, so «Повернути» in a toast still
/// works after the page that showed it is gone.
/// </summary>
public sealed class RecipeActions(CatalogState catalog, ToastService toasts, NavigationManager nav)
{
    private const string VariantSuffix = " — варіант";

    /// <summary>A draft copy without the photo and the batch history; opens it with the name ready to change.</summary>
    public async Task CreateVariantAsync(RecipeDto source)
    {
        var name = source.Name.Trim();
        var max = RecipeValidator.MaxNameLength - VariantSuffix.Length;
        if (name.Length > max) name = name[..max].TrimEnd();
        var variant = new RecipeDto(Guid.CreateVersion7(), source.Line, name + VariantSuffix, source.Description,
            source.Weight, source.TimeMinutes, source.NextBatchSize(), PhotoUrl: null, source.Items);

        if (await catalog.SaveRecipeAsync(variant) is not SaveResult<RecipeDto>.Saved)
        {
            toasts.Show("Не вдалося створити варіант", ToastKind.Error);
            return;
        }
        toasts.Show("Створено варіант");
        nav.NavigateTo(Lines.RecipeUrl(variant.Line, variant.Id) + "?new=true");
    }

    /// <summary>Deletes at once; the toast offers to bring the recipe back.</summary>
    public async Task DeleteAsync(RecipeDto recipe)
    {
        try
        {
            await catalog.DeleteRecipeAsync(recipe);
        }
        catch (HttpRequestException)
        {
            toasts.Show("Не вдалося видалити", ToastKind.Error);
            return;
        }
        toasts.Show($"„{recipe.Name}“ видалено", ToastKind.Deleted, new ToastAction("Повернути", () => RestoreAsync(recipe)));
    }

    private async Task RestoreAsync(RecipeDto recipe)
    {
        try
        {
            if (await catalog.RestoreRecipeAsync(recipe) is not null) return;
        }
        catch (HttpRequestException)
        {
        }
        toasts.Show("Не вдалося повернути рецепт", ToastKind.Error);
    }
}
