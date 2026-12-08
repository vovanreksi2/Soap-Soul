using Microsoft.JSInterop;

namespace SoapAndSoul.Client.Services;

/// <summary>
/// The browser's localStorage, for what should survive closing the app on this device (brewing sessions, the last line,
/// the sort). Synchronous, so state can be read before the first render. It never throws: a missing or full storage
/// (private mode) just means nothing is kept.
/// </summary>
public sealed class DeviceStorage(IJSRuntime js)
{
    public string? Get(string key)
    {
        try { return js is IJSInProcessRuntime sync ? sync.Invoke<string?>("localStorage.getItem", key) : null; }
        catch (Exception) { return null; }
    }

    public void Set(string key, string value)
    {
        try { (js as IJSInProcessRuntime)?.InvokeVoid("localStorage.setItem", key, value); }
        catch (Exception) { }
    }

    public void Remove(string key)
    {
        try { (js as IJSInProcessRuntime)?.InvokeVoid("localStorage.removeItem", key); }
        catch (Exception) { }
    }
}
