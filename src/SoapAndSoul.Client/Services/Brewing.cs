using System.Text.Json;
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
    private int _pieces = pieces;
    private decimal? _pieceWeight;
    private int? _minutes;

    public Guid RecipeId { get; } = recipeId;
    public Guid BatchId { get; } = batchId;
    public DateTimeOffset StartedAt { get; } = startedAt;

    /// <summary>Raised after every change worth keeping (for the device storage).</summary>
    public event Action? Changed;

    public int Pieces
    {
        get => _pieces;
        set { _pieces = value; Changed?.Invoke(); }
    }

    /// <summary>Ingredients ticked off as added.</summary>
    public HashSet<Guid> Added { get; } = [];

    /// <summary>The ingredient ticked last, for the picture's caption.</summary>
    public Guid? LastTicked { get; set; }

    /// <summary>The minutes the user typed over the measured ones; null: the measured ones count.</summary>
    public int? Minutes
    {
        get => _minutes;
        set { _minutes = value; Changed?.Invoke(); }
    }

    /// <summary>The weight of one piece the user typed over the recipe's; null: the recipe's counts.</summary>
    public decimal? PieceWeight
    {
        get => _pieceWeight;
        set { _pieceWeight = value; Changed?.Invoke(); }
    }

    /// <summary>The timer has started (the first tick); it runs while the brewing screen is open and visible.</summary>
    public bool TimerStarted { get; private set; }

    private TimeSpan _elapsed;
    private DateTimeOffset? _runningSince;

    public bool IsRunning => _runningSince is not null;

    /// <summary>What the timer has counted so far, running time included.</summary>
    public TimeSpan Elapsed(DateTimeOffset now) => _elapsed + (_runningSince is { } since && now > since ? now - since : TimeSpan.Zero);

    /// <summary>Whole minutes counted, rounded to the nearest; what «12 хв» shows.</summary>
    public int MeasuredMinutes(DateTimeOffset now) => (int)Math.Round(Elapsed(now).TotalMinutes, MidpointRounding.AwayFromZero);

    /// <summary>Counts from now, if the timer was started (it is not before the first tick).</summary>
    public void Resume(DateTimeOffset now)
    {
        if (TimerStarted) _runningSince ??= now;
    }

    public void Pause(DateTimeOffset now)
    {
        if (_runningSince is not { } since) return;
        _elapsed += now > since ? now - since : TimeSpan.Zero;
        _runningSince = null;
        Changed?.Invoke();
    }

    /// <summary>Ticks the ingredient, or unticks it. The first tick starts the timer.</summary>
    public void Toggle(Guid ingredientId, DateTimeOffset now)
    {
        if (Added.Remove(ingredientId))
        {
            Changed?.Invoke();
            return;
        }
        Added.Add(ingredientId);
        LastTicked = ingredientId;
        if (!TimerStarted)
        {
            TimerStarted = true;
            _runningSince = now;
        }
        Changed?.Invoke();
    }

    internal StoredBrewSession ToStored(DateTimeOffset now) =>
        new(RecipeId, BatchId, Pieces, StartedAt, [.. Added], LastTicked, Minutes, PieceWeight, TimerStarted, Elapsed(now).TotalSeconds);

    /// <summary>Null when the stored values make no sense (damaged storage).</summary>
    internal static BrewSession? Restore(StoredBrewSession stored)
    {
        if (stored.RecipeId == Guid.Empty || stored.BatchId == Guid.Empty) return null;
        if (stored.Pieces is < BatchRequest.MinPieces or > BatchRequest.MaxPieces) return null;
        if (!double.IsFinite(stored.ElapsedSeconds) || stored.ElapsedSeconds < 0 || stored.ElapsedSeconds > TimeSpan.FromDays(7).TotalSeconds) return null;
        var session = new BrewSession(stored.RecipeId, stored.BatchId, stored.Pieces, stored.StartedAt)
        {
            TimerStarted = stored.TimerStarted,
            _elapsed = TimeSpan.FromSeconds(stored.ElapsedSeconds),
            _minutes = stored.Minutes is >= BatchRequest.MinMinutes and <= BatchRequest.MaxMinutes ? stored.Minutes : null,
            _pieceWeight = stored.PieceWeight is > 0 and <= BatchRequest.MaxPieceWeight ? stored.PieceWeight : null,
            LastTicked = stored.LastTicked,
        };
        session.Added.UnionWith(stored.Added ?? []);
        return session;
    }

    /// <summary>A copy under a new batch id, with the ticks, the timer (paused) and the typed values, for «Повернути».</summary>
    internal BrewSession Reopened(DateTimeOffset now)
    {
        Pause(now);
        var copy = new BrewSession(RecipeId, Guid.CreateVersion7(), Pieces, StartedAt)
        {
            LastTicked = LastTicked,
            _minutes = _minutes,
            _pieceWeight = _pieceWeight,
            TimerStarted = TimerStarted,
            _elapsed = _elapsed,
        };
        copy.Added.UnionWith(Added);
        return copy;
    }
}

/// <summary>A session as kept on the device. It loads paused: the time away is not counted.</summary>
public sealed record StoredBrewSession(
    Guid RecipeId, Guid BatchId, int Pieces, DateTimeOffset StartedAt, List<Guid>? Added, Guid? LastTicked,
    int? Minutes, decimal? PieceWeight, bool TimerStarted, double ElapsedSeconds);

public enum BrewOutcome { Failed, Recorded, RecipeGone }

/// <summary>
/// Brewing («Зварити»): opens the brewing screen, keeps one session per recipe and records the batch. Lives as long
/// as the app, so «Повернути» in the toast works after the brewing screen is gone. Navigation stays with the page: a
/// response that arrives after she left must not move her.
/// </summary>
public sealed class Brewing
{
    private const string StorageKey = "soapandsoul:brew:v1";

    private readonly CatalogState catalog;
    private readonly ToastService toasts;
    private readonly NavigationManager nav;
    private readonly IJSRuntime js;
    private readonly DeviceStorage storage;

    public Brewing(CatalogState catalog, ToastService toasts, NavigationManager nav, IJSRuntime js, DeviceStorage storage)
    {
        (this.catalog, this.toasts, this.nav, this.js, this.storage) = (catalog, toasts, nav, js, storage);
        Load();
    }

    /// <summary>A session older than this starts over: it is another day's batch.</summary>
    public static readonly TimeSpan Expiry = TimeSpan.FromHours(12);

    private readonly Dictionary<Guid, BrewSession> _sessions = [];

    /// <summary>The last batch recorded per recipe, so an older toast's «Повернути» does not bring back its session.</summary>
    private readonly Dictionary<Guid, Guid> _lastRecorded = [];

    /// <summary>Recipes whose brewing screen is being opened from within the app (taken by the page as it loads).</summary>
    private readonly HashSet<Guid> _opening = [];

    /// <summary>Takes the sessions kept on the device: not the expired, not the damaged ones.</summary>
    private void Load()
    {
        if (storage.Get(StorageKey) is not { Length: > 0 } json) return;
        try
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var stored in JsonSerializer.Deserialize<List<StoredBrewSession>>(json) ?? [])
            {
                if (stored is null || now - stored.StartedAt >= Expiry || stored.StartedAt > now.AddMinutes(5)) continue;
                if (BrewSession.Restore(stored) is { } session) Track(session);
            }
        }
        catch (JsonException) { storage.Remove(StorageKey); }
    }

    private void Track(BrewSession session)
    {
        _sessions[session.RecipeId] = session;
        session.Changed += Persist;
    }

    /// <summary>Writes the sessions to the device (on every change, and from the brewing screen as the timer runs).</summary>
    public void Persist()
    {
        var now = DateTimeOffset.UtcNow;
        var live = _sessions.Values.Where(s => now - s.StartedAt < Expiry).Select(s => s.ToStored(now)).ToList();
        if (live.Count == 0) storage.Remove(StorageKey);
        else storage.Set(StorageKey, JsonSerializer.Serialize(live));
    }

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
        var created = new BrewSession(recipe.Id, Guid.CreateVersion7(), pieces, DateTimeOffset.UtcNow);
        Track(created);
        return created;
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

    /// <summary>
    /// Records the batch (the page lets one attempt run at a time). The measured time is sent whenever the timer ran, the weight only when
    /// everything was ticked (<paramref name="measured"/>). On failure the error is shown and the session is kept for a
    /// retry (same batch id).
    /// </summary>
    /// <param name="measured">The time and the weight of one piece to write into the recipe.</param>
    public async Task<BrewOutcome> RecordAsync(RecipeDto recipe, BrewSession session, (int Minutes, decimal? PieceWeight)? measured = null)
    {
        try
        {
            var request = new BatchRequest(session.Pieces, measured?.Minutes, measured?.PieceWeight);
            if (await catalog.RecordBatchAsync(recipe, session.BatchId, request) is null)
            {
                _sessions.Remove(recipe.Id);
                Persist();
                toasts.Show("Цей рецепт видалили на іншому пристрої", ToastKind.Error);
                return BrewOutcome.RecipeGone;
            }
        }
        catch (Exception) // offline, timeout, server error: nothing is lost, the same batch id is sent again
        {
            toasts.Show("Не вдалося записати партію", ToastKind.Error);
            return BrewOutcome.Failed;
        }

        if (_sessions.TryGetValue(recipe.Id, out var current) && current == session)
        {
            _sessions.Remove(recipe.Id);
            Persist();
        }
        _lastRecorded[recipe.Id] = session.BatchId;
        return BrewOutcome.Recorded;
    }

    /// <summary>«Партію записано: N шт» with «Повернути»; shown once the brewing screen is gone.</summary>
    public void ShowRecorded(RecipeDto recipe, BrewSession session) =>
        toasts.Show($"Партію записано: {session.Pieces} шт", ToastKind.Ok,
            new ToastAction("Повернути", () => UndoAsync(recipe, session)));

    /// <summary>
    /// Removes the batch (the server also puts back the recipe's time and weight) and, if it was the last one recorded,
    /// brings the ticked session back under a new batch id. Returns that session. Returns null in two cases: the batch could not be
    /// removed (an error toast is shown), or it was removed but the session was not restored (another batch was recorded
    /// since, or a session already exists); nothing is shown then.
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
        var reopened = session.Reopened(DateTimeOffset.UtcNow);
        Track(reopened);
        Persist();
        return reopened;
    }
}
