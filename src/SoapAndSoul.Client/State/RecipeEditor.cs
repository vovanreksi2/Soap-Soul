using SoapAndSoul.Client.Services;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Selection;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Client.State;

public enum SaveStatus { Saved, Pending, Saving, Invalid, Failed }

/// <summary>
/// Working copy of one recipe with auto-save: every change is saved about a second after the
/// last edit, and immediately when the screen closes or the app goes to the background.
/// </summary>
public sealed class RecipeEditor : IDisposable
{
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(900);

    private readonly CatalogState catalog;
    private readonly ToastService toasts;

    private CancellationTokenSource? _debounce;
    private Task? _saving;
    private int _changeSeq;
    private int _savedSeq;

    /// <summary>The copy last saved or received from the server: the common ancestor when a save conflicts.</summary>
    private RecipeDto _base;

    public RecipeEditor(RecipeDto recipe, CatalogState catalog, ToastService toasts)
    {
        Draft = recipe;
        _base = recipe;
        this.catalog = catalog;
        this.toasts = toasts;
        catalog.Changed += OnCatalogChanged;
    }

    public RecipeDto Draft { get; private set; }
    public SaveStatus Status { get; private set; } = SaveStatus.Saved;
    public string? StatusMessage { get; private set; }

    public bool IsDirty => _changeSeq != _savedSeq;

    public CosmeticLine Line => Draft.Line;

    public event Action? Changed;

    public void Update(Func<RecipeDto, RecipeDto> change)
    {
        Draft = change(Draft);
        _changeSeq++;
        Status = SaveStatus.Pending;
        StatusMessage = null;
        Changed?.Invoke();
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        _debounce?.Cancel();
        _debounce = new CancellationTokenSource();
        var token = _debounce.Token;
        _ = Task.Delay(Debounce, token).ContinueWith(
            t => { if (!t.IsCanceled) _ = FlushAsync(); },
            TaskScheduler.Current);
    }

    /// <summary>Saves pending changes now; safe to call repeatedly.</summary>
    public async Task FlushAsync()
    {
        _debounce?.Cancel();
        while (IsDirty && Status is not (SaveStatus.Invalid or SaveStatus.Failed) || _saving is not null)
        {
            if (_saving is not null) { await _saving; continue; }
            _saving = SaveOnceAsync();
            try { await _saving; }
            finally { _saving = null; }
        }
    }

    private async Task SaveOnceAsync()
    {
        var snapshot = Draft;
        var seq = _changeSeq;

        var errors = RecipeValidator.Validate(snapshot, catalog.Lookup);
        if (!errors.IsValid)
        {
            SetStatus(SaveStatus.Invalid, errors.Values.First()[0]);
            return;
        }

        SetStatus(SaveStatus.Saving);
        var result = await catalog.SaveRecipeAsync(snapshot);
        switch (result)
        {
            case SaveResult<RecipeDto>.Saved { Value: var saved }:
                _savedSeq = seq;
                _base = saved;
                // Keep what is on screen and take only what the server sets: the server trims the name, and writing that
                // back into the field being typed in would drop a trailing space.
                Draft = WithServerFields(Draft, saved);
                SetStatus(IsDirty ? SaveStatus.Pending : SaveStatus.Saved);
                break;
            case SaveResult<RecipeDto>.Conflict { Current: var current }:
                var ancestor = _base;
                _base = current;
                if (RecipeMerge.Merge(ancestor, Draft, current) is { } merged)
                {
                    // Our edits and the server's touch different fields/items (e.g. an undo of a batch bumped the
                    // version): keep both and save once more with the server's version.
                    Draft = merged;
                    if (merged == current) _savedSeq = _changeSeq;
                    SetStatus(IsDirty ? SaveStatus.Pending : SaveStatus.Saved);
                    break;
                }
                Draft = current;
                _savedSeq = _changeSeq;
                SetStatus(SaveStatus.Saved);
                toasts.Show("Рецепт змінили на іншому пристрої — показано новішу версію", ToastKind.Info);
                break;
            case SaveResult<RecipeDto>.Missing:
                _savedSeq = _changeSeq;
                SetStatus(SaveStatus.Failed, "Рецепт видалено");
                toasts.Show("Цей рецепт видалили на іншому пристрої", ToastKind.Error);
                break;
            case SaveResult<RecipeDto>.Invalid { Errors: var e }:
                SetStatus(SaveStatus.Invalid, e.Values.FirstOrDefault()?.FirstOrDefault() ?? "Помилка даних");
                break;
            case SaveResult<RecipeDto>.Failed { Message: var message }:
                SetStatus(SaveStatus.Failed, message);
                break;
        }
    }

    /// <summary>
    /// Takes what the server owns (version, draft status, last batch) from <paramref name="server"/> and keeps the
    /// edits of <paramref name="local"/>.
    /// </summary>
    private static RecipeDto WithServerFields(RecipeDto local, RecipeDto server) => local with
    {
        Version = server.Version,
        UpdatedAt = server.UpdatedAt,
        CreatedAt = server.CreatedAt,
        IsDraft = server.IsDraft,
        LastBatch = server.LastBatch,
    };

    /// <summary>
    /// The catalog's copy changed under the editor. A batch recorded or undone while the recipe is on screen changes the
    /// draft status and the last batch (same version: take those and keep the edits). It may also change the recipe's time
    /// and weight (a newer version: take the whole copy, unless there are unsaved edits; those are saved next, the save
    /// conflicts and the edits are merged on top of the newer copy, see <see cref="RecipeMerge"/>).
    /// </summary>
    private void OnCatalogChanged()
    {
        if (catalog.Recipe(Line, Draft.Id) is not { } c) return;
        if (c.Version != Draft.Version)
        {
            if (IsDirty || _saving is not null || c.UpdatedAt <= Draft.UpdatedAt) return;
            Draft = c;
            _base = c;
            Changed?.Invoke();
            return;
        }
        if (c.IsDraft == Draft.IsDraft && c.LastBatch == Draft.LastBatch) return;
        Draft = Draft with { IsDraft = c.IsDraft, LastBatch = c.LastBatch };
        Changed?.Invoke();
    }

    /// <summary>Takes the server's copy after a change made elsewhere (e.g. an ingredient was deleted).</summary>
    public void ReplaceFromServer(RecipeDto current)
    {
        _debounce?.Cancel();
        Draft = current;
        _base = current;
        _savedSeq = _changeSeq;
        SetStatus(SaveStatus.Saved);
    }

    /// <summary>Retries after a failed save (e.g. the connection came back).</summary>
    public Task RetryAsync()
    {
        if (Status is SaveStatus.Failed or SaveStatus.Invalid) Status = SaveStatus.Pending;
        return FlushAsync();
    }

    private void SetStatus(SaveStatus status, string? message = null)
    {
        Status = status;
        StatusMessage = message;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        catalog.Changed -= OnCatalogChanged;
        _debounce?.Cancel();
    }
}
