using Microsoft.JSInterop;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// The open layers in the order they opened: the screen first, then every sheet, dialog and the photo viewer on top of
/// it. This stack alone decides which layer is on top: Escape closes the newest layer, one per press, and a swipe down on
/// a sheet's grabber or title closes that sheet only while it is the newest layer (`js/app.js` calls
/// <see cref="OnEscape"/>); Enter presses a sheet's main button only while <see cref="IsTop"/> says it is on top.
/// Components never handle Escape themselves.
/// </summary>
public sealed class EscapeStack(IJSRuntime js)
{
    private readonly List<Layer> _layers = [];
    private DotNetObjectReference<EscapeStack>? _self;
    private int _nextId;
    private bool _closing;

    /// <summary>Starts listening; called once by the layout.</summary>
    public async Task StartAsync()
    {
        if (_self is not null) return;
        _self = DotNetObjectReference.Create(this);
        await js.InvokeVoidAsync("soapAndSoul.onEscape", _self);
    }

    /// <summary>
    /// Puts a layer on top; disposing it takes the layer off, wherever it is in the stack. <paramref name="close"/> gets
    /// true when the press first took the focus out of a field (it ends an edit in place). A sheet or viewer renders
    /// <see cref="Layer.Id"/> as <c>data-layer</c>.
    /// </summary>
    public Layer Push(Func<bool, Task> close)
    {
        var layer = new Layer(this, ++_nextId, close);
        _layers.Add(layer);
        return layer;
    }

    /// <summary>
    /// Called from JS on Escape (<paramref name="layer"/> is null) or a swipe down on a sheet (its layer id): closes the
    /// newest layer, or nothing when the swiped sheet is not the newest one.
    /// </summary>
    [JSInvokable]
    public async Task OnEscape(bool leftField, int? layer)
    {
        if (_closing || _layers.Count == 0) return;
        var top = _layers[^1];
        if (layer is { } id && top.Id != id) return;
        _closing = true;
        try { await top.Close(leftField); }
        finally { _closing = false; }
    }

    /// <summary>Called from JS before Enter presses a sheet's main button.</summary>
    [JSInvokable]
    public bool IsTop(int layer) => _layers.Count > 0 && _layers[^1].Id == layer;

    public sealed class Layer : IDisposable
    {
        private readonly EscapeStack _stack;

        internal Layer(EscapeStack stack, int id, Func<bool, Task> close)
        {
            _stack = stack;
            Id = id;
            Close = close;
        }

        public int Id { get; }

        internal Func<bool, Task> Close { get; }

        public void Dispose() => _stack._layers.Remove(this);
    }
}
