using Microsoft.JSInterop;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// New versions of the installed app. The service worker caches a new version in the background and takes over
/// (`js/app.js` asks it to look when the app comes back to the screen and every hour), but the running page keeps the
/// old one until it reloads. Then «Доступна нова версія» stays on screen until «Оновити», which saves pending edits
/// first. Never reloads by itself: unsaved edits and a batch being brewed live only in memory.
/// </summary>
public sealed class AppUpdates(ToastService toasts, IJSRuntime js)
{
    private readonly List<Func<Task<bool>>> _beforeReload = [];
    private DotNetObjectReference<AppUpdates>? _self;
    private int _holds;
    private bool _ready, _reloading;
    private Toast? _toast;

    /// <summary>Starts listening; called once by the layout.</summary>
    public async Task StartAsync()
    {
        if (_self is not null) return;
        _self = DotNetObjectReference.Create(this);
        await js.InvokeVoidAsync("soapAndSoul.updates.watch", _self);
    }

    /// <summary>Called from JS when a new version has taken over.</summary>
    [JSInvokable]
    public void OnUpdateReady()
    {
        _ready = true;
        Refresh();
    }

    /// <summary>
    /// Runs before «Оновити» reloads the app, e.g. to save the recipe being edited. Returns false when something
    /// would be lost (the save failed): the app is then not reloaded.
    /// </summary>
    public IDisposable BeforeReload(Func<Task<bool>> save)
    {
        _beforeReload.Add(save);
        return new Release(() => _beforeReload.Remove(save));
    }

    /// <summary>Keeps «Оновити» out of sight while held, e.g. while brewing: a reload would lose the ticks.</summary>
    public IDisposable Hold()
    {
        _holds++;
        Refresh();
        return new Release(() =>
        {
            _holds--;
            Refresh();
        });
    }

    private void Refresh()
    {
        if (!_ready || _reloading) return;
        if (_holds > 0)
        {
            if (_toast is not null) toasts.Dismiss(_toast);
            _toast = null;
            return;
        }
        _toast ??= toasts.Show("Доступна нова версія", ToastKind.Info, new ToastAction("Оновити", ReloadAsync), sticky: true);
    }

    private async Task ReloadAsync()
    {
        _toast = null; // the toast closes as its action runs
        _reloading = true;
        foreach (var save in _beforeReload.ToArray())
        {
            bool saved;
            try { saved = await save(); }
            catch (Exception) { saved = false; } // runs from a toast: report, never throw
            if (saved) continue;
            _reloading = false;
            toasts.Show("Зміни не збережено — оновлення відкладено", ToastKind.Error);
            Refresh(); // «Оновити» comes back for another try
            return;
        }
        await js.InvokeVoidAsync("soapAndSoul.updates.reload");
    }

    private sealed class Release(Action release) : IDisposable
    {
        private Action? _release = release;

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
