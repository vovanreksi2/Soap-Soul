using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Client.Services;

/// <summary>Outcome of a save; the API answers stale versions with the current copy.</summary>
public abstract record SaveResult<T>
{
    public sealed record Saved(T Value) : SaveResult<T>;
    public sealed record Conflict(T Current) : SaveResult<T>;
    public sealed record Missing : SaveResult<T>;
    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : SaveResult<T>;
    public sealed record Failed(string Message) : SaveResult<T>;
}

/// <summary>
/// Where the app reads and writes data. Today it is the HTTP API (<see cref="HttpDataStore"/>);
/// an offline store (IndexedDB + sync queue) can implement the same interfaces later.
/// </summary>
/// <summary>The parameters of <c>GET /api/ingredients</c> that «Комора» uses (see <c>IngredientQuery</c> on the server).</summary>
/// <param name="Scope"><c>pantry</c> or <c>catalog</c>.</param>
/// <param name="Sort"><c>missing</c> or <c>name</c>.</param>
public sealed record IngredientListQuery(CosmeticLine? Line, IReadOnlyList<CategoryKey> Categories, string Scope, string? Search, string Sort, int Skip, int Take);

/// <param name="Total">How many ingredients match the query, before it was paged.</param>
public sealed record IngredientListPage(IReadOnlyList<IngredientDto> Items, int Total);

public interface IIngredientStore
{
    Task<IReadOnlyList<IngredientDto>> ListIngredientsAsync(CosmeticLine line, CancellationToken ct = default);

    /// <summary>One page of the pantry (or of the reference outside it), each ingredient with its <see cref="IngredientDto.RecipeCount"/>.</summary>
    Task<IngredientListPage> QueryIngredientsAsync(IngredientListQuery query, CancellationToken ct = default);
    Task<SaveResult<IngredientDto>> SaveIngredientAsync(IngredientDto ingredient, CancellationToken ct = default);
    Task DeleteIngredientAsync(Guid id, CancellationToken ct = default);

    /// <summary>Undoes a delete.</summary>
    /// <returns>The restored ingredient; null when the server does not know it.</returns>
    Task<IngredientDto?> RestoreIngredientAsync(Guid id, CancellationToken ct = default);
}

public interface IRecipeStore
{
    Task<IReadOnlyList<RecipeDto>> ListRecipesAsync(CosmeticLine line, CancellationToken ct = default);

    /// <returns>Null when the recipe is unknown or deleted.</returns>
    Task<RecipeDto?> GetRecipeAsync(Guid id, CancellationToken ct = default);
    Task<SaveResult<RecipeDto>> SaveRecipeAsync(RecipeDto recipe, CancellationToken ct = default);
    Task DeleteRecipeAsync(Guid id, CancellationToken ct = default);

    /// <summary>Undoes a delete.</summary>
    /// <returns>The restored recipe; null when the server does not know it.</returns>
    Task<RecipeDto?> RestoreRecipeAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Records a batch made now. Sending the same batch id again records it once. A batch with minutes or weight also
    /// writes them into the recipe.
    /// </summary>
    /// <returns>The recipe with its new last batch; null when the recipe is gone.</returns>
    Task<RecipeDto?> RecordBatchAsync(Guid recipeId, Guid batchId, BatchRequest batch, CancellationToken ct = default);

    /// <summary>Undoes a recorded batch.</summary>
    /// <returns>The recipe; null when the recipe is gone.</returns>
    Task<RecipeDto?> UndoBatchAsync(Guid recipeId, Guid batchId, CancellationToken ct = default);
}

/// <summary>Settings shared by every device (the hourly rate).</summary>
public interface ISettingsStore
{
    Task<SettingsDto> GetSettingsAsync(CancellationToken ct = default);
    Task<SaveResult<SettingsDto>> SaveSettingsAsync(SettingsDto settings, CancellationToken ct = default);
}

/// <summary>The supplier sites prices are read from («Ціни з сайтів»).</summary>
public interface ISiteStore
{
    Task<IReadOnlyList<SiteDto>> ListSitesAsync(CancellationToken ct = default);

    /// <summary>
    /// Reads the sites and applies what they list (this ingredient's packs only when <paramref name="ingredientId"/> is given).
    /// Sending the same <paramref name="id"/> again returns the same answer. Throws when the server cannot be reached.
    /// </summary>
    Task<PriceRefreshDto> RefreshPricesAsync(Guid id, Guid? ingredientId, CancellationToken ct = default);

    /// <summary>Takes a refresh back.</summary>
    /// <returns>False when the server no longer knows it or nothing could be restored.</returns>
    Task<bool> UndoPriceRefreshAsync(Guid id, CancellationToken ct = default);
}

public interface IImageStore
{
    /// <returns>URL of the stored image.</returns>
    Task<string> UploadAsync(Stream content, string contentType, CancellationToken ct = default);
}

public abstract record DraftResult
{
    public sealed record Ok(RecipeDraftDto Draft) : DraftResult;
    public sealed record Failed(string Message) : DraftResult;
}

/// <summary>Turns dictated text into a recipe draft on the server (a language model does the parsing).</summary>
public interface IRecipeDraftService
{
    /// <summary>False when the server has no language model configured.</summary>
    Task<bool> IsAvailableAsync(CancellationToken ct = default);

    Task<DraftResult> DraftAsync(RecipeDraftRequest request, CancellationToken ct = default);
}
