using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SoapAndSoul.Client.State;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Client.Services;

/// <summary>A batch being made: kept until it is recorded, so «Вийти» or Back lose nothing.</summary>
/// <param name="BatchId">Sent with every attempt to record it, so a retry records it once.</param>
public sealed class BrewSession(Guid recipeId, Guid batchId, int pieces, DateTimeOffset startedAt)
{
    public Guid RecipeId { get; } = recipeId;
    public Guid BatchId { get; } = batchId;
    public DateTimeOffset StartedAt { get; } = startedAt;
    public int Pieces { get; set; } = pieces;

    /// <summary>Ingredients ticked off as added.</summary>
    public HashSet<Guid> Added { get; } = [];

    /// <summary>The ingredient ticked last, for the picture's caption.</summary>
    public Guid? LastTicked { get; set; }

    /// <summary>Ticks the ingredient, or unticks it.</summary>
    public void Toggle(Guid ingredientId)
    {
        if (Added.Remove(ingredientId)) return;
        Added.Add(ingredientId);
        LastTicked = ingredientId;
    }
}

public enum BrewOutcome { Failed, Recorded, RecipeGone }

/// <summary>
/// Brewing («Зварити»): opens the brewing screen, keeps one session per recipe in memory and records the batch.
/// Lives as long as the app, so «Повернути» in the toast works after the brewing screen is gone. Navigation stays
/// with the page: a response that arrives after she left must not move her.
/// </summary>
public sealed class Brewing(CatalogState catalog, ToastService toasts, NavigationManager nav, IJSRuntime js)
{
    /// <summary>A session older than this starts over: it is another day's batch.</summary>
    public static readonly TimeSpan Expiry = TimeSpan.FromHours(12);

    private readonly Dictionary<Guid, BrewSession> _sessions = [];

    /// <summary>The last batch recorded per recipe, so an older toast's «Повернути» does not bring back its session.</summary>
    private readonly Dictionary<Guid, Guid> _lastRecorded = [];

    /// <summary>Recipes whose brewing screen is being opened from within the app (taken by the page as it loads).</summary>
    private readonly HashSet<Guid> _opening = [];

    public void Open(RecipeDto recipe)
    {
        _opening.Add(recipe.Id);
        nav.NavigateTo(Lines.BrewUrl(recipe.Line, recipe.Id));
    }

    /// <summary>True once after <see cref="Open"/>: the page came from within the app, so leaving can go back in history.</summary>
    public bool TakeOpenedInApp(Guid recipeId) => _opening.Remove(recipeId);

    /// <summary>The session in progress, or a new one starting from the last batch's count.</summary>
    public BrewSession SessionFor(RecipeDto recipe)
    {
        if (_sessions.TryGetValue(recipe.Id, out var session) && DateTimeOffset.UtcNow - session.StartedAt < Expiry)
            return session;
        var pieces = Math.Clamp(recipe.NextBatchSize(), BatchRequest.MinPieces, BatchRequest.MaxPieces);
        return _sessions[recipe.Id] = new BrewSession(recipe.Id, Guid.CreateVersion7(), pieces, DateTimeOffset.UtcNow);
    }

    /// <summary>Back to where the brewing screen was opened from; to the recipe when it was opened by its address.</summary>
    public async Task LeaveAsync(RecipeDto recipe, bool openedInApp)
    {
        if (!openedInApp)
        {
            nav.NavigateTo(Lines.RecipeUrl(recipe.Line, recipe.Id), replace: true);
            return;
        }
        // Wait for the previous page, so what is shown next (the toast) is placed for that page.
        var left = new TaskCompletionSource();
        void OnChanged(object? sender, Microsoft.AspNetCore.Components.Routing.LocationChangedEventArgs e) => left.TrySetResult();
        nav.LocationChanged += OnChanged;
        try
        {
            await js.InvokeVoidAsync("soapAndSoul.back");
            await Task.WhenAny(left.Task, Task.Delay(1000));
        }
        finally { nav.LocationChanged -= OnChanged; }
    }

    /// <summary>Records the batch (the page lets one attempt run at a time). On failure the error is shown and the session is kept for a retry (same batch id).</summary>
    public async Task<BrewOutcome> RecordAsync(RecipeDto recipe, BrewSession session)
    {
        try
        {
            if (await catalog.RecordBatchAsync(recipe, session.BatchId, session.Pieces) is null)
            {
                _sessions.Remove(recipe.Id);
                toasts.Show("Цей рецепт видалили на іншому пристрої", ToastKind.Error);
                return BrewOutcome.RecipeGone;
            }
        }
        catch (Exception) // offline, timeout, server error: nothing is lost, the same batch id is sent again
        {
            toasts.Show("Не вдалося записати партію", ToastKind.Error);
            return BrewOutcome.Failed;
        }

        if (_sessions.TryGetValue(recipe.Id, out var current) && current == session) _sessions.Remove(recipe.Id);
        _lastRecorded[recipe.Id] = session.BatchId;
        return BrewOutcome.Recorded;
    }

    /// <summary>«Партію записано: N шт» with «Повернути»; shown once the brewing screen is gone.</summary>
    public void ShowRecorded(RecipeDto recipe, BrewSession session) =>
        toasts.Show($"Партію записано: {session.Pieces} шт", ToastKind.Ok,
            new ToastAction("Повернути", () => UndoAsync(recipe, session)));

    /// <summary>
    /// Removes the batch and, if it was the last one recorded, brings the session back under a new batch id.
    /// Returns that session. Returns null in two cases: the batch could not be removed (an error toast is shown), or it was removed
    /// but the session was not restored (another batch was recorded since, or a session already exists); nothing is shown then.
    /// </summary>
    public async Task<BrewSession?> UndoAsync(RecipeDto recipe, BrewSession session)
    {
        try
        {
            if (await catalog.UndoBatchAsync(recipe, session.BatchId) is null)
            {
                toasts.Show("Цей рецепт видалили на іншому пристрої", ToastKind.Error);
                return null;
            }
        }
        catch (Exception) // runs from a toast, after the page may be gone: report, never throw
        {
            toasts.Show("Не вдалося повернути", ToastKind.Error);
            return null;
        }
        if (_lastRecorded.GetValueOrDefault(recipe.Id) != session.BatchId || _sessions.ContainsKey(recipe.Id)) return null;
        _lastRecorded.Remove(recipe.Id);
        var restored = new BrewSession(recipe.Id, Guid.CreateVersion7(), session.Pieces, session.StartedAt) { LastTicked = session.LastTicked };
        restored.Added.UnionWith(session.Added);
        return _sessions[recipe.Id] = restored;
    }
}
