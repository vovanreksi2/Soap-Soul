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
}

/// <summary>
/// Brewing («Зварити»): opens the brewing screen, keeps one session per recipe in memory and records the batch.
/// Lives as long as the app, so «Повернути» in the toast works after the brewing screen is gone.
/// </summary>
public sealed class Brewing(CatalogState catalog, ToastService toasts, NavigationManager nav, IJSRuntime js)
{
    /// <summary>A session older than this starts over: it is another day's batch.</summary>
    public static readonly TimeSpan Expiry = TimeSpan.FromHours(12);

    private readonly Dictionary<Guid, BrewSession> _sessions = [];

    /// <summary>Recipes whose brewing screen was opened from within the app, so leaving it can go back in history.</summary>
    private readonly HashSet<Guid> _openedHere = [];

    private bool _recording;

    public void Open(RecipeDto recipe)
    {
        _openedHere.Add(recipe.Id);
        nav.NavigateTo(Lines.BrewUrl(recipe.Line, recipe.Id));
    }

    /// <summary>The session in progress, or a new one starting from the last batch's count.</summary>
    public BrewSession SessionFor(RecipeDto recipe)
    {
        if (_sessions.TryGetValue(recipe.Id, out var session) && DateTimeOffset.UtcNow - session.StartedAt < Expiry)
            return session;
        var pieces = Math.Clamp(recipe.NextBatchSize(), BatchRequest.MinPieces, BatchRequest.MaxPieces);
        return _sessions[recipe.Id] = new BrewSession(recipe.Id, Guid.CreateVersion7(), pieces, DateTimeOffset.UtcNow);
    }

    /// <summary>Back to where the brewing screen was opened from; to the recipe when it was opened by its address.</summary>
    public async Task LeaveAsync(RecipeDto recipe)
    {
        if (_openedHere.Remove(recipe.Id)) await js.InvokeVoidAsync("soapAndSoul.back");
        else nav.NavigateTo(Lines.RecipeUrl(recipe.Line, recipe.Id), replace: true);
    }

    /// <summary>Records the batch and leaves; the toast offers «Повернути».</summary>
    /// <returns>False when it could not be recorded: the screen stays, ready to try again.</returns>
    public async Task<bool> FinishAsync(RecipeDto recipe, BrewSession session)
    {
        if (_recording) return false; // a double tap records once
        _recording = true;
        try
        {
            if (await catalog.RecordBatchAsync(recipe, session.BatchId, session.Pieces) is null)
            {
                _sessions.Remove(recipe.Id);
                toasts.Show("Цей рецепт видалили на іншому пристрої", ToastKind.Error);
                _openedHere.Remove(recipe.Id);
                nav.NavigateTo(Lines.ListUrl(recipe.Line), replace: true);
                return true;
            }
        }
        catch (Exception) // offline, timeout, server error: nothing is lost, the same batch id is sent again
        {
            toasts.Show("Не вдалося записати партію", ToastKind.Error);
            return false;
        }
        finally { _recording = false; }

        _sessions.Remove(recipe.Id);
        toasts.Show($"Партію записано: {session.Pieces} шт", ToastKind.Ok,
            new ToastAction("Повернути", () => UndoAsync(recipe, session)));
        await LeaveAsync(recipe);
        return true;
    }

    /// <summary>Removes the batch and brings the session back (count and ticks), under a new batch id.</summary>
    private async Task UndoAsync(RecipeDto recipe, BrewSession session)
    {
        try
        {
            if (await catalog.UndoBatchAsync(recipe, session.BatchId) is null) return; // the recipe is gone
        }
        catch (Exception) // runs from a toast, after the page may be gone: report, never throw
        {
            toasts.Show("Не вдалося повернути", ToastKind.Error);
            return;
        }
        if (_sessions.ContainsKey(recipe.Id)) return; // a new batch was started meanwhile
        var restored = new BrewSession(recipe.Id, Guid.CreateVersion7(), session.Pieces, session.StartedAt);
        restored.Added.UnionWith(session.Added);
        _sessions[recipe.Id] = restored;
    }
}
