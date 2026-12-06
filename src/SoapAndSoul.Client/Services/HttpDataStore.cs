using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Client.Services;

public sealed class HttpDataStore(HttpClient http) : IIngredientStore, IRecipeStore, IImageStore, IRecipeDraftService
{
    private Task<FeaturesDto?>? _features;

    public async Task<IReadOnlyList<IngredientDto>> ListIngredientsAsync(CosmeticLine line, CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<IngredientDto>>($"api/ingredients?line={line}", ct) ?? [];

    public Task<SaveResult<IngredientDto>> SaveIngredientAsync(IngredientDto ingredient, CancellationToken ct = default) =>
        PutAsync($"api/ingredients/{ingredient.Id}", ingredient, ct);

    public async Task DeleteIngredientAsync(Guid id, CancellationToken ct = default) =>
        (await http.DeleteAsync($"api/ingredients/{id}", ct)).EnsureSuccessStatusCode();

    public async Task<IReadOnlyList<RecipeDto>> ListRecipesAsync(CosmeticLine line, CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<RecipeDto>>($"api/recipes?line={line}", ct) ?? [];

    public Task<SaveResult<RecipeDto>> SaveRecipeAsync(RecipeDto recipe, CancellationToken ct = default) =>
        PutAsync($"api/recipes/{recipe.Id}", recipe, ct);

    public async Task DeleteRecipeAsync(Guid id, CancellationToken ct = default) =>
        (await http.DeleteAsync($"api/recipes/{id}", ct)).EnsureSuccessStatusCode();

    public async Task<RecipeDto?> GetRecipeAsync(Guid id, CancellationToken ct = default) =>
        await RecipeOrNullAsync(await http.GetAsync($"api/recipes/{id}", ct), ct);

    public async Task<RecipeDto?> RestoreRecipeAsync(Guid id, CancellationToken ct = default) =>
        await RecipeOrNullAsync(await http.PostAsync($"api/recipes/{id}/restore", null, ct), ct);

    public async Task<RecipeDto?> RecordBatchAsync(Guid recipeId, Guid batchId, int pieces, CancellationToken ct = default) =>
        await RecipeOrNullAsync(await http.PutAsJsonAsync($"api/recipes/{recipeId}/batches/{batchId}", new BatchRequest(pieces), ct), ct);

    public async Task<RecipeDto?> UndoBatchAsync(Guid recipeId, Guid batchId, CancellationToken ct = default) =>
        await RecipeOrNullAsync(await http.DeleteAsync($"api/recipes/{recipeId}/batches/{batchId}", ct), ct);

    /// <summary>The recipe in the response; null on 404; throws on any other failure.</summary>
    private static async Task<RecipeDto?> RecipeOrNullAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RecipeDto>(ct);
    }

    public async Task<string> UploadAsync(Stream content, string contentType, CancellationToken ct = default)
    {
        using var file = new StreamContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var form = new MultipartFormDataContent { { file, "file", "photo" } };
        var response = await http.PostAsync("api/images", form, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ImageUploadResult>(ct))!.Url;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        _features ??= http.GetFromJsonAsync<FeaturesDto>("api/features", ct);
        try
        {
            return (await _features)?.VoiceDrafts == true;
        }
        catch (HttpRequestException)
        {
            _features = null;
            return false;
        }
    }

    public async Task<DraftResult> DraftAsync(RecipeDraftRequest request, CancellationToken ct = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("api/recipe-drafts", request, ct);
        }
        catch (HttpRequestException)
        {
            return new DraftResult.Failed("Немає з’єднання з сервером.");
        }
        if (response.IsSuccessStatusCode)
            return new DraftResult.Ok((await response.Content.ReadFromJsonAsync<RecipeDraftDto>(ct))!);

        var problem = await response.Content.ReadFromJsonAsync<Problem>(ct);
        var message = problem?.Errors?.Values.FirstOrDefault()?.FirstOrDefault() ?? problem?.Detail;
        return new DraftResult.Failed(message ?? $"Сервер відповів {(int)response.StatusCode}.");
    }

    private async Task<SaveResult<T>> PutAsync<T>(string url, T body, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PutAsJsonAsync(url, body, ct);
        }
        catch (HttpRequestException)
        {
            return new SaveResult<T>.Failed("Немає з’єднання з сервером.");
        }

        switch (response.StatusCode)
        {
            case HttpStatusCode.OK or HttpStatusCode.Created:
                return new SaveResult<T>.Saved((await response.Content.ReadFromJsonAsync<T>(ct))!);
            case HttpStatusCode.Conflict:
                return new SaveResult<T>.Conflict((await response.Content.ReadFromJsonAsync<T>(ct))!);
            case HttpStatusCode.NotFound:
                return new SaveResult<T>.Missing();
            case HttpStatusCode.BadRequest:
                var problem = await response.Content.ReadFromJsonAsync<ValidationProblem>(ct);
                return new SaveResult<T>.Invalid(problem?.Errors ?? new Dictionary<string, string[]>());
            default:
                return new SaveResult<T>.Failed($"Сервер відповів {(int)response.StatusCode}.");
        }
    }

    private sealed record ValidationProblem(Dictionary<string, string[]>? Errors);

    private sealed record Problem(string? Detail, Dictionary<string, string[]>? Errors);
}
