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

    /// <summary>How many ingredients and entries the undo restored; null until the refresh is undone.</summary>
    public int? Restored { get; set; }
}

/// <summary>One read of a site: when it finished and either what it found or why it failed.</summary>
public sealed record SiteRead(DateTimeOffset At, IReadOnlyList<SiteProduct>? Products, string? Error);

/// <summary>
/// What the refreshes share, kept in memory (the app runs on one instance): the last read of each site, which a refresh reuses for
/// <c>Sites:PauseMinutes</c> (so a site is read at most once in that time, a failed read included); the lock that lets one refresh
/// apply at a time (reads happen inside it); the product pages that gave nothing; and the recent refreshes, for repeats and undo.
/// </summary>
public sealed class PriceRefreshState(IConfiguration configuration, IHostApplicationLifetime lifetime)
{
    /// <summary>The whole read of a site, however many requests: under the client's own 100 s timeout and the host's 230 s.</summary>
    public static readonly TimeSpan ReadBudget = TimeSpan.FromSeconds(60);

    private const int KeptRefreshes = 20;
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(15);

    private readonly TimeSpan _pause = TimeSpan.FromMinutes(configuration.GetValue("Sites:PauseMinutes", 5.0));
    private readonly Dictionary<string, SiteRead> _reads = [];
    private readonly Dictionary<Guid, StoredRefresh> _refreshes = [];
    private readonly object _gate = new();

    /// <summary>One refresh applies at a time.</summary>
    public SemaphoreSlim ApplyLock { get; } = new(1, 1);

    /// <summary>
    /// Product pages that were fetched for extra information and gave none, so they are not fetched again (and do not use up the
    /// page budget of every read). Forgotten on a restart. Used only while holding <see cref="ApplyLock"/>.
    /// </summary>
    public HashSet<string> NoExtraInfo { get; } = [];

    /// <summary>
    /// The last read of the site if it finished less than the pause ago (a failed one too), otherwise a new read with its own
    /// budget. Call it while holding <see cref="ApplyLock"/>. Throws <see cref="InvalidOperationException"/> for a reused failure.
    /// </summary>
    public async Task<SiteRead> ReadAsync(string site, Func<CancellationToken, Task<IReadOnlyList<SiteProduct>>> read, CancellationToken ct)
    {
        SiteRead? last;
        lock (_gate) _reads.TryGetValue(site, out last);
        if (last is null || DateTimeOffset.UtcNow - last.At >= _pause)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.ApplicationStopping);
            cts.CancelAfter(ReadBudget);
            try
            {
                last = new SiteRead(DateTimeOffset.UtcNow, await read(cts.Token), null);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && !lifetime.ApplicationStopping.IsCancellationRequested)
            {
                // A failure is kept too (the site is not asked again within the pause); the caller's own cancellation is not a failure.
                last = new SiteRead(DateTimeOffset.UtcNow, null, ex.Message);
                lock (_gate) _reads[site] = last;
                throw;
            }
            lock (_gate) _reads[site] = last;
        }
        return last.Products is null ? throw new InvalidOperationException($"The last read of {site} failed: {last.Error}") : last;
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
