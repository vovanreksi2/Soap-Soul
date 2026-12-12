using Microsoft.JSInterop;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// The open layers in the order they opened: the screen first, then every sheet, dialog and the photo viewer on top of
/// it. Escape, and a swipe down on a sheet's grabber or header, close the newest layer only, one per press
/// (`js/app.js` calls <see cref="OnEscape"/>). Components never handle Escape themselves.
/// </summary>
public sealed class EscapeStack(IJSRuntime js)
{
    private readonly List<Layer> _layers = [];
    private DotNetObjectReference<EscapeStack>? _self;
    private bool _closing;

    /// <summary>True while the press being handled first took the focus out of a field (it ends an edit in place).</summary>
    public bool LeftField { get; private set; }

    /// <summary>Starts listening; called once by the layout.</summary>
    public async Task StartAsync()
    {
        if (_self is not null) return;
        _self = DotNetObjectReference.Create(this);
        await js.InvokeVoidAsync("soapAndSoul.onEscape", _self);
    }

    /// <summary>Puts a layer on top; disposing it takes the layer off, wherever it is in the stack.</summary>
    public IDisposable Push(Func<Task> close)
    {
        var layer = new Layer(this, close);
        _layers.Add(layer);
        return layer;
    }

    /// <summary>Called from JS on Escape or a swipe down: closes the newest layer.</summary>
    [JSInvokable]
    public async Task OnEscape(bool leftField)
    {
        if (_closing || _layers.Count == 0) return;
        _closing = true;
        LeftField = leftField;
        try { await _layers[^1].Close(); }
        finally
        {
            LeftField = false;
            _closing = false;
        }
    }

    private sealed class Layer(EscapeStack stack, Func<Task> close) : IDisposable
    {
        public Func<Task> Close { get; } = close;

        public void Dispose() => stack._layers.Remove(this);
    }
}
