using SoapAndSoul.Client.Services;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Costing;
using SoapAndSoul.Domain.Shopping;

namespace SoapAndSoul.Client.State;

/// <summary>
/// In-memory copy of ingredients and recipes, shared by all screens. A line lists the ingredients of its categories, so one
/// ingredient can be in several lines' lists (the fragrance of soap is also perfume's): there is one object per id, and a
/// save, delete or reload of it reaches every loaded line that holds it.
/// </summary>
public sealed class CatalogState(IIngredientStore ingredients, IRecipeStore recipes, ISettingsStore settings)
{
    private sealed class LineData
    {
        public List<IngredientDto> Ingredients { get; set; } = [];
        public List<RecipeDto> Recipes { get; set; } = [];
        public Task? Loading { get; set; }

        /// <summary>
        /// Recipes written locally (the copy, or null for a removal) while a list of this line is on its way: the list was
        /// read before the write, so it must not undo it.
        /// </summary>
        public Dictionary<Guid, RecipeDto?>? Written { get; set; }

        public int Pending { get; set; }
    }

    private readonly Dictionary<CosmeticLine, LineData> _lines = Lines.All.ToDictionary(l => l, _ => new LineData());

    /// <summary>The one copy of every ingredient of the loaded lines, by id: costs and stock are looked up per row on every render.</summary>
    private readonly Dictionary<Guid, IngredientDto> _ingredientsById = [];

    public event Action? Changed;

    /// <summary>
    /// Raised by <see cref="ReloadLoadedAsync"/> (the server changed ingredients, e.g. a price refresh) for screens that hold
    /// ingredients outside the loaded lines, such as «Комора»; the reload waits for their handlers.
    /// </summary>
    public event Func<Task>? Reloading;

    /// <summary>Counts local writes; <see cref="Absorb"/> uses it to ignore a page fetched before a write.</summary>
    private long _clock;
    private readonly Dictionary<Guid, long> _written = [];

    /// <summary>The value to hand to <see cref="Absorb"/> for a request that starts now.</summary>
    public long Stamp => _clock;

    /// <summary>Settings shared by every device; the hourly rate turns a recipe's time into labour.</summary>
    public SettingsDto Settings { get; private set; } = new(0);

    public decimal HourlyRate => Settings.HourlyRate;

    /// <summary>The cost of one piece, materials and labour.</summary>
    /// <summary>The cost of a batch of <paramref name="pieces"/>; consumables count once.</summary>
    public decimal BatchCost(RecipeDto recipe, int pieces) => CostCalculator.BatchCost(recipe, Lookup, HourlyRate, pieces);

    public PieceCost Cost(RecipeDto recipe) => CostCalculator.PieceCost(recipe, Lookup, HourlyRate);

    /// <summary>Saves the hourly rate; on a conflict the server's copy is taken.</summary>
    public async Task<SaveResult<SettingsDto>> SaveSettingsAsync(SettingsDto dto)
    {
        var result = await settings.SaveSettingsAsync(dto with { Version = Settings.Version });
        if (Returned(result) is { } current && current != Settings)
        {
            Settings = current;
            Changed?.Invoke();
        }
        return result;
    }

    public Task EnsureLoadedAsync(CosmeticLine line, bool force = false)
    {
        var data = _lines[line];
        if (force || data.Loading is null || data.Loading.IsFaulted) data.Loading = LoadAsync(line, data);
        return data.Loading;
    }

    /// <summary>Loads the lines that were loaded before again (the server changed their ingredients, e.g. a price refresh).</summary>
    public Task ReloadLoadedAsync() => Task.WhenAll(
        _lines.Where(l => l.Value.Loading is { IsFaulted: false }).Select(l => EnsureLoadedAsync(l.Key, force: true))
            .Concat(Reloading?.GetInvocationList().Cast<Func<Task>>().Select(h => h()) ?? []));

    private async Task LoadAsync(CosmeticLine line, LineData data)
    {
        var i = ingredients.ListIngredientsAsync(line);
        var r = BeginRecipes(line, data);
        var s = settings.GetSettingsAsync();
        var old = data.Ingredients;
        data.Ingredients = [.. await i];
        PutMany([.. data.Ingredients], line); // a copy: PutMany replaces entries of the lists
        // Gone from this line; it stays while another loaded line still lists it.
        var listed = data.Ingredients.Select(n => n.Id).ToHashSet();
        var elsewhere = _lines.Values.SelectMany(l => l.Ingredients).Select(x => x.Id).ToHashSet();
        foreach (var gone in old.Where(o => !listed.Contains(o.Id) && !elsewhere.Contains(o.Id)))
            _ingredientsById.Remove(gone.Id);
        data.Recipes = await r();
        Settings = await s;
        Changed?.Invoke();
    }

    /// <summary>
    /// Starts reading a line's recipes. Recipes written locally until the list arrives are put back over it: the server
    /// may have answered before the save, and a recipe created right after the page opened would vanish from the screen.
    /// </summary>
    private Func<Task<List<RecipeDto>>> BeginRecipes(CosmeticLine line, LineData data)
    {
        data.Pending++;
        data.Written ??= [];
        var request = recipes.ListRecipesAsync(line);
        return async () =>
        {
            try
            {
                var list = new List<RecipeDto>(await request);
                foreach (var (id, dto) in data.Written!)
                {
                    var at = list.FindIndex(x => x.Id == id);
                    if (dto is null) { if (at >= 0) list.RemoveAt(at); }
                    else if (at >= 0) list[at] = dto;
                    else list.Add(dto);
                }
                return list;
            }
            finally { if (--data.Pending == 0) data.Written = null; }
        };
    }

    private void Wrote(RecipeDto dto) => _lines[dto.Line].Written?[dto.Id] = dto;

    private void Removed(RecipeDto dto) => _lines[dto.Line].Written?[dto.Id] = null;

    public IReadOnlyList<IngredientDto> Ingredients(CosmeticLine line) => _lines[line].Ingredients;
    public IReadOnlyList<RecipeDto> Recipes(CosmeticLine line) => _lines[line].Recipes;

    public IngredientDto? Ingredient(Guid id) => _ingredientsById.GetValueOrDefault(id);

    public RecipeDto? Recipe(CosmeticLine line, Guid id) => _lines[line].Recipes.FirstOrDefault(r => r.Id == id);

    public Func<Guid, IngredientDto?> Lookup => Ingredient;

    /// <summary>The ingredients in «Треба замовити» that are of the loaded lines (the recipe list loads every line): the number on the «Комора» button.</summary>
    public int ToOrderCount() => _ingredientsById.Values.Count(i => Stock.Of(i) == StockState.ToOrder);

    /// <summary>
    /// Takes ingredients that «Комора» fetched (a page of them, from any line) as the one copy of each, so a save or a delete
    /// made elsewhere finds the same object. A copy written locally after the request started
    /// (<paramref name="since"/> is <see cref="Stamp"/> from before it) is newer than the page: it is kept.
    /// </summary>
    /// <param name="notify">Raise <see cref="Changed"/> (an open form takes over refreshed prices); a page that only shows its own fetch needs none.</param>
    public void Absorb(IReadOnlyList<IngredientDto> fetched, long since, bool notify = false)
    {
        PutMany([.. fetched.Where(i => !_written.TryGetValue(i.Id, out var at) || at <= since)], loading: null);
        if (notify) Changed?.Invoke();
    }

    public async Task<SaveResult<IngredientDto>> SaveIngredientAsync(IngredientDto dto)
    {
        var result = await ingredients.SaveIngredientAsync(dto);
        if (Returned(result) is { } saved)
        {
            Put(saved);
            Changed?.Invoke();
        }
        return result;
    }

    /// <summary>Deletes the ingredient; recipes hide its items (and show them again on restore), so they are reloaded.</summary>
    public async Task DeleteIngredientAsync(IngredientDto dto)
    {
        await ingredients.DeleteIngredientAsync(dto.Id);
        foreach (var data in _lines.Values) data.Ingredients.RemoveAll(i => i.Id == dto.Id);
        _ingredientsById.Remove(dto.Id);
        Written(dto.Id);
        await ReloadRecipesAsync(dto.Category);
        Changed?.Invoke();
    }

    /// <summary>Brings a deleted ingredient back with its places in recipes, which are reloaded.</summary>
    /// <returns>False when it no longer exists.</returns>
    public async Task<bool> RestoreIngredientAsync(IngredientDto dto)
    {
        if (await ingredients.RestoreIngredientAsync(dto.Id) is not { } restored) return false;
        Put(restored);
        await ReloadRecipesAsync(restored.Category);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Stores the one copy of an ingredient: replaced in every list that holds it and added to the loaded lines that use its category.</summary>
    /// <param name="loading">The line being loaded, which adds the ingredient itself.</param>
    private void Put(IngredientDto ingredient, CosmeticLine? loading = null)
    {
        Written(ingredient.Id);
        PutMany([ingredient], loading);
    }

    private void Written(Guid id) => _written[id] = ++_clock;

    private void PutMany(IReadOnlyList<IngredientDto> batch, CosmeticLine? loading)
    {
        foreach (var ingredient in batch) _ingredientsById[ingredient.Id] = ingredient;
        foreach (var (line, data) in _lines)
        {
            var at = new Dictionary<Guid, int>(data.Ingredients.Count);
            for (var k = 0; k < data.Ingredients.Count; k++) at[data.Ingredients[k].Id] = k;
            foreach (var ingredient in batch)
            {
                if (at.TryGetValue(ingredient.Id, out var index)) data.Ingredients[index] = ingredient;
                else if (line != loading && Categories.LinesOf(ingredient.Category).Contains(line) && data.Loading is { IsFaulted: false })
                {
                    at[ingredient.Id] = data.Ingredients.Count;
                    data.Ingredients.Add(ingredient);
                }
            }
        }
    }

    /// <summary>The recipes of every loaded line that uses the category (a deleted or restored ingredient hides or shows its items).</summary>
    private async Task ReloadRecipesAsync(CategoryKey category)
    {
        foreach (var line in Categories.LinesOf(category))
        {
            var data = _lines[line];
            if (data.Loading is { IsFaulted: false }) data.Recipes = await BeginRecipes(line, data)();
        }
    }

    /// <summary>
    /// Sets the stock state. If the ingredient was changed elsewhere meanwhile, sets it on that copy instead, once.
    /// </summary>
    /// <returns>False when it could not be saved.</returns>
    public async Task<bool> SetStockAsync(IngredientDto ingredient, StockState state)
    {
        var current = Ingredient(ingredient.Id) ?? ingredient;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            switch (await SaveIngredientAsync(Stock.With(current, state)))
            {
                case SaveResult<IngredientDto>.Saved:
                    return true;
                case SaveResult<IngredientDto>.Conflict conflict:
                    if (Stock.Of(conflict.Current) == state) return true;
                    current = conflict.Current;
                    break;
                default:
                    return false;
            }
        }
        return false;
    }

    public async Task<SaveResult<RecipeDto>> SaveRecipeAsync(RecipeDto dto)
    {
        var result = await recipes.SaveRecipeAsync(dto);
        if (Returned(result) is { } saved)
        {
            Wrote(saved);
            Replace(_lines[dto.Line].Recipes, saved, r => r.Id);
        }
        else if (result is SaveResult<RecipeDto>.Missing)
        {
            Removed(dto);
            _lines[dto.Line].Recipes.RemoveAll(r => r.Id == dto.Id);
            Changed?.Invoke();
        }
        return result;
    }

    public async Task DeleteRecipeAsync(RecipeDto dto)
    {
        await recipes.DeleteRecipeAsync(dto.Id);
        Removed(dto);
        _lines[dto.Line].Recipes.RemoveAll(r => r.Id == dto.Id);
        Changed?.Invoke();
    }

    /// <summary>Undoes a delete.</summary>
    /// <returns>Null when the server no longer knows the recipe.</returns>
    public async Task<RecipeDto?> RestoreRecipeAsync(RecipeDto dto)
    {
        var restored = await recipes.RestoreRecipeAsync(dto.Id);
        if (restored is not null) { Wrote(restored); Replace(_lines[dto.Line].Recipes, restored, r => r.Id); }
        return restored;
    }

    /// <summary>Records a batch; the list then shows it (last batch, draft status, «Нещодавні» order).</summary>
    /// <returns>The recipe; null when it was deleted meanwhile (it leaves the list).</returns>
    public async Task<RecipeDto?> RecordBatchAsync(RecipeDto recipe, Guid batchId, BatchRequest batch) =>
        Take(recipe, await recipes.RecordBatchAsync(recipe.Id, batchId, batch));

    /// <summary>Undoes a recorded batch.</summary>
    /// <returns>The recipe; null when it was deleted meanwhile.</returns>
    public async Task<RecipeDto?> UndoBatchAsync(RecipeDto recipe, Guid batchId) =>
        Take(recipe, await recipes.UndoBatchAsync(recipe.Id, batchId));

    private RecipeDto? Take(RecipeDto recipe, RecipeDto? current)
    {
        var list = _lines[recipe.Line].Recipes;
        if (current is not null) Wrote(current); else Removed(recipe);
        if (current is not null && list.FirstOrDefault(r => r.Id == recipe.Id) is { } known
            && known.Version != current.Version && known.UpdatedAt > current.UpdatedAt)
        {
            // A save overtook this slow batch request: keep the newer content, take only what the batch changed.
            Replace(list, known with { IsDraft = current.IsDraft, LastBatch = current.LastBatch }, r => r.Id);
        }
        else if (current is not null) Replace(list, current, r => r.Id);
        else if (list.RemoveAll(r => r.Id == recipe.Id) > 0) Changed?.Invoke();
        return current;
    }

    /// <summary>The server's copy after a save: the saved value, or the current one on a conflict.</summary>
    private static T? Returned<T>(SaveResult<T> result) where T : class => result switch
    {
        SaveResult<T>.Saved s => s.Value,
        SaveResult<T>.Conflict c => c.Current,
        _ => null,
    };

    private void Replace<T>(List<T> list, T item, Func<T, Guid> id)
    {
        var index = list.FindIndex(x => id(x) == id(item));
        if (index >= 0) list[index] = item;
        else list.Add(item);
        Changed?.Invoke();
    }
}
