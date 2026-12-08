using System.Text.Json;
using SoapAndSoul.Client.Services;
using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Client.State;

/// <summary>«Нещодавні» → «За назвою» → «Дешевші спершу».</summary>
public enum RecipeSort { Recent, Name, Cheapest }

/// <summary>
/// Search, sort and filter of the recipe list, kept per line while the app is open. The last line and the sort of each
/// line also survive closing the app (this device only); the search text and the ingredient filter do not.
/// </summary>
public sealed class ListState
{
    private const string Key = "soapandsoul:list:v1";

    public sealed class Filters(Action? changed = null)
    {
        private RecipeSort _sort = RecipeSort.Recent;

        public string Query { get; set; } = "";

        public RecipeSort Sort
        {
            get => _sort;
            set
            {
                if (_sort == value) return;
                _sort = value;
                changed?.Invoke();
            }
        }

        public Guid? IngredientId { get; set; }
    }

    /// <summary>The stored shape. Unknown or damaged values are ignored one by one.</summary>
    private sealed record Stored(string? Line, Dictionary<string, string>? Sorts);

    private readonly DeviceStorage _storage;
    private readonly Dictionary<CosmeticLine, Filters> _filters;
    private CosmeticLine _lastLine = CosmeticLine.Soap;

    public ListState(DeviceStorage storage)
    {
        _storage = storage;
        _filters = Lines.All.ToDictionary(l => l, _ => new Filters(Save));
        Load();
    }

    public Filters For(CosmeticLine line) => _filters[line];

    public CosmeticLine LastLine
    {
        get => _lastLine;
        set
        {
            if (_lastLine == value) return;
            _lastLine = value;
            Save();
        }
    }

    private void Load()
    {
        if (_storage.Get(Key) is not { Length: > 0 } json) return;
        try
        {
            if (JsonSerializer.Deserialize<Stored>(json) is not { } stored) return;
            if (Enum.TryParse<CosmeticLine>(stored.Line, out var line) && Enum.IsDefined(line)) _lastLine = line;
            foreach (var (name, sort) in stored.Sorts ?? [])
            {
                if (Enum.TryParse<CosmeticLine>(name, out var l) && Enum.IsDefined(l)
                    && Enum.TryParse<RecipeSort>(sort, out var s) && Enum.IsDefined(s))
                    _filters[l].Sort = s;
            }
        }
        catch (JsonException) { _storage.Remove(Key); }
    }

    private void Save() => _storage.Set(Key, JsonSerializer.Serialize(new Stored(
        _lastLine.ToString(), _filters.ToDictionary(f => f.Key.ToString(), f => f.Value.Sort.ToString()))));
}
