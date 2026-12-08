using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Sites;

/// <summary>What a refresh changed in one ingredient, so «Повернути» can take it back.</summary>
/// <param name="WrittenVersion">The version the refresh gave the ingredient; undo skips it once someone saved it since.</param>
/// <param name="Prices">Packs whose price or «немає на сайті» mark changed, with their values before.</param>
/// <param name="AddedPacks">Tiles the refresh added.</param>
public sealed record IngredientUndo(Guid IngredientId, Guid WrittenVersion, IReadOnlyList<PackUndo> Prices, IReadOnlyList<Guid> AddedPacks);

public sealed record PackUndo(Guid PackId, decimal Price, bool Gone);

/// <summary>A catalog entry the refresh added.</summary>
public sealed record NewProductUndo(Guid IngredientId, Guid WrittenVersion);

public sealed record RefreshUndo(IReadOnlyList<IngredientUndo> Ingredients, IReadOnlyList<NewProductUndo> NewProducts)
{
    public static readonly RefreshUndo Empty = new([], []);
}

/// <summary>A refresh that was applied: its answer (so a repeated request gets the same one) and how to take it back.</summary>
public sealed class StoredRefresh(PriceRefreshDto result, RefreshUndo undo)
{
    public PriceRefreshDto Result { get; } = result;
    public RefreshUndo Undo { get; } = undo;
    public DateTimeOffset At { get; } = DateTimeOffset.UtcNow;
    public bool Undone { get; set; }
}

/// <summary>
/// What the refreshes share, kept in memory (the app runs on one instance): the last read of each site, which a refresh reuses for
/// <c>Sites:PauseMinutes</c> (so a site is read at most once in that time, a failed read included, and simultaneous refreshes share
/// one read); the lock that lets one refresh apply at a time; and the recent refreshes, for repeats and undo.
/// </summary>
public sealed class PriceRefreshState(IConfiguration configuration, IHostApplicationLifetime lifetime)
{
    /// <summary>The whole read of a site, however many requests: under the client's own 100 s timeout and the host's 230 s.</summary>
    public static readonly TimeSpan ReadBudget = TimeSpan.FromSeconds(60);

    private const int KeptRefreshes = 20;
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(15);

    private sealed class SiteRead
    {
        public Task<IReadOnlyList<SiteProduct>> Task { get; set; } = null!;
        public DateTimeOffset? Finished { get; set; }
    }

    private readonly TimeSpan _pause = TimeSpan.FromMinutes(configuration.GetValue("Sites:PauseMinutes", 5.0));
    private readonly Dictionary<string, SiteRead> _reads = [];
    private readonly Dictionary<Guid, StoredRefresh> _refreshes = [];
    private readonly object _gate = new();

    /// <summary>One refresh applies at a time.</summary>
    public SemaphoreSlim ApplyLock { get; } = new(1, 1);

    /// <summary>
    /// The products of a site: the read in progress or finished less than the pause ago, otherwise a new read. The read has its own
    /// budget (it does not stop when the request that started it does, because others may be waiting for it).
    /// </summary>
    public Task<IReadOnlyList<SiteProduct>> ReadAsync(string site, Func<CancellationToken, Task<IReadOnlyList<SiteProduct>>> read)
    {
        lock (_gate)
        {
            if (_reads.TryGetValue(site, out var current) && (current.Finished is null || DateTimeOffset.UtcNow - current.Finished < _pause))
                return current.Task;
            var entry = new SiteRead();
            entry.Task = Task.Run(async () =>
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
                cts.CancelAfter(ReadBudget);
                try { return await read(cts.Token); }
                finally { lock (_gate) entry.Finished = DateTimeOffset.UtcNow; }
            });
            _reads[site] = entry;
            return entry.Task;
        }
    }

    public StoredRefresh? Get(Guid id)
    {
        lock (_gate) return _refreshes.GetValueOrDefault(id);
    }

    public void Add(Guid id, StoredRefresh refresh)
    {
        lock (_gate)
        {
            var cutoff = DateTimeOffset.UtcNow - KeptFor;
            foreach (var old in _refreshes.Where(r => r.Value.At < cutoff).Select(r => r.Key).ToList()) _refreshes.Remove(old);
            while (_refreshes.Count >= KeptRefreshes) _refreshes.Remove(_refreshes.MinBy(r => r.Value.At).Key);
            _refreshes[id] = refresh;
        }
    }
}
