namespace SoapAndSoul.Client.Services;

public enum ToastKind { Ok, Deleted, Info, Error }

/// <summary>A button in a toast, such as «Повернути».</summary>
public sealed record ToastAction(string Label, Func<Task> Run);

public sealed record Toast(Guid Id, string Text, ToastKind Kind, ToastAction? Action = null)
{
    public string Icon => Kind switch
    {
        ToastKind.Deleted => "ph-trash",
        ToastKind.Info => "ph-info",
        ToastKind.Error => "ph-warning-circle",
        _ => "ph-check-circle",
    };

    public string CssClass => Kind switch
    {
        ToastKind.Deleted => "del",
        ToastKind.Info => "info",
        ToastKind.Error => "error",
        _ => "ok",
    };
}

/// <summary>
/// Short auto-dismissing notifications at the bottom of the screen. A toast with an action stays 8 s, long enough to
/// reach «Повернути»; a sticky one stays until its action runs or it is dismissed. Actions must not depend on the page
/// that showed the toast.
/// </summary>
public sealed class ToastService
{
    private const int ActionMs = 8000, ErrorMs = 4000, DefaultMs = 2200;

    private readonly List<Toast> _toasts = [];

    public IReadOnlyList<Toast> Toasts => _toasts;
    public event Action? Changed;

    public Toast Show(string text, ToastKind kind = ToastKind.Ok, ToastAction? action = null, bool sticky = false)
    {
        var toast = new Toast(Guid.NewGuid(), text, kind, action);
        _toasts.Add(toast);
        Changed?.Invoke();
        if (!sticky) _ = RemoveLaterAsync(toast, action is not null ? ActionMs : kind == ToastKind.Error ? ErrorMs : DefaultMs);
        return toast;
    }

    /// <summary>Closes the toast without running its action.</summary>
    public void Dismiss(Toast toast) => Remove(toast);

    /// <summary>Closes the toast and runs its action once.</summary>
    public async Task RunAsync(Toast toast)
    {
        if (toast.Action is null || !Remove(toast)) return;
        await toast.Action.Run();
    }

    private async Task RemoveLaterAsync(Toast toast, int delayMs)
    {
        await Task.Delay(delayMs);
        Remove(toast);
    }

    private bool Remove(Toast toast)
    {
        if (!_toasts.Remove(toast)) return false;
        Changed?.Invoke();
        return true;
    }
}
