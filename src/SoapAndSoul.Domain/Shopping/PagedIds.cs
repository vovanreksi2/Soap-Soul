namespace SoapAndSoul.Domain.Shopping;

/// <summary>
/// The ids a paged list shows, in the order they were first shown, and how to ask for the next page. The list keeps its order
/// while the person changes things (a stock mark, a delete), but the server's order moves: a row that was toggled sits where it
/// was shown and somewhere else on the server. So the next page cannot start at "how many were fetched": it starts earlier by
/// the rows of this list that left or moved (a row that arrives only pushes the unseen rows later), takes that many more rows
/// plus the arrivals, and what is already shown is dropped from the answer. Changes in other lists do not matter here.
/// </summary>
public sealed class PagedIds
{
    private readonly List<Guid> _ids = [];
    private readonly HashSet<Guid> _shown = [];
    private readonly HashSet<Guid> _left = [];
    private readonly HashSet<Guid> _elsewhere = [];
    /// <summary>How far into the server's order the pages have reached (the end of the last window).</summary>
    private int _offset;
    /// <summary>Rows of this list that left or moved since the last window was asked for; each may have shifted the unseen rows one place earlier.</summary>
    private int _lowering;
    private int _asked;
    private int _nextSkip;
    private int _changesAtNext;

    /// <summary>The ids in the order they were shown.</summary>
    public IReadOnlyList<Guid> Ids => _ids;

    /// <summary>How many match: the server's number, adjusted by what was left or returned since.</summary>
    public int Total { get; private set; }

    /// <summary>Local changes since the first page: each may have moved a row across the edge of the pages already shown.</summary>
    public int Changes { get; private set; }

    /// <summary>The last page brought nothing new, so there is no more even if <see cref="Total"/> says so.</summary>
    public bool Done { get; private set; }

    /// <summary>The ids shown that still match (not deleted, not moved out of the list).</summary>
    public int Present => _ids.Count - _left.Count;

    public bool More => !Done && Present + _elsewhere.Count < Total;

    /// <summary>The first page: what is shown becomes exactly this.</summary>
    /// <param name="shownElsewhere">Ids that another list already shows: they are counted here (the server lists them here) but not drawn twice.</param>
    public void Replace(IEnumerable<Guid> ids, int total, Func<Guid, bool>? shownElsewhere = null)
    {
        _ids.Clear();
        _shown.Clear();
        _left.Clear();
        _elsewhere.Clear();
        Changes = 0;
        _lowering = 0;
        _asked = 0;
        _offset = 0;
        Done = false;
        Total = total;
        foreach (var id in ids)
        {
            _offset++;
            if (shownElsewhere?.Invoke(id) == true) _elsewhere.Add(id);
            else if (_shown.Add(id)) _ids.Add(id);
        }
    }

    /// <summary>Where the next page starts, and how many rows it takes (at most <paramref name="maxTake"/>).</summary>
    public (int Skip, int Take) Next(int pageSize, int maxTake)
    {
        _asked = _lowering;
        _nextSkip = Math.Max(0, _offset - _lowering);
        _changesAtNext = Changes;
        return (_nextSkip, Math.Min(maxTake, pageSize + _lowering + _elsewhere.Count));
    }

    /// <summary>
    /// The next page (the window <see cref="Next"/> asked for): only the ids not shown yet are added. A window that brought only
    /// ids already shown does not end the list while it moved on in the server's order; the next window is asked.
    /// <paramref name="total"/> is the server's, unless a change was made while the page was on its way (then it may be older than
    /// that change and the local count stays).
    /// </summary>
    /// <returns>How many ids were added.</returns>
    public int Append(IEnumerable<Guid> ids, int total, Func<Guid, bool>? shownElsewhere = null)
    {
        var added = 0;
        var returned = 0;
        foreach (var id in ids)
        {
            returned++;
            if (_elsewhere.Contains(id)) continue;
            if (shownElsewhere?.Invoke(id) == true && !_shown.Contains(id)) { _elsewhere.Add(id); continue; }
            if (!_shown.Add(id)) continue;
            _ids.Add(id);
            added++;
        }
        // The window ended at skip + returned in the server's order as it was read: from there on, only later changes lower the start.
        // A window that brought nothing new still moved on (a capped window may even end before the old offset), so it does not end
        // the list; only an empty one does.
        Done = returned == 0;
        if (returned > 0)
        {
            _offset = _nextSkip + returned;
            _lowering = Math.Max(0, _lowering - _asked);
        }
        if (Changes == _changesAtNext) Total = total;
        return added;
    }

    /// <summary>A row was toggled and stays in the list: it may now sit elsewhere on the server.</summary>
    public void Moved()
    {
        Changes++;
        _lowering++;
    }

    /// <summary>A shown id no longer matches (deleted, or its change takes it out of the list). It stays in place for «Повернути».</summary>
    public void Left(Guid id)
    {
        if (!_shown.Contains(id) || !_left.Add(id)) return;
        Total = Math.Max(0, Total - 1);
        Changes++;
        _lowering++;
    }

    /// <summary>A shown id that had left matches again (restored, or toggled back).</summary>
    public void Returned(Guid id)
    {
        if (!_left.Remove(id)) return;
        Total++;
        Changes++;
    }

    /// <summary>
    /// An id's change was applied to this list (several lists, one per group, see them all): <paramref name="matches"/> says
    /// whether it matches this list now. A shown id leaves or returns; an id shown in another list arrives here (its row stays
    /// in the other list) or departs again, and is never added by a later page.
    /// </summary>
    public void Track(Guid id, bool matches)
    {
        if (_shown.Contains(id))
        {
            if (matches) Returned(id); else Left(id);
        }
        else if (matches ? _elsewhere.Add(id) : _elsewhere.Remove(id))
        {
            Total = Math.Max(0, Total + (matches ? 1 : -1));
            Changes++;
        }
    }

    /// <summary>A new id at the top; the server will place it by its own order.</summary>
    public void Added(Guid id)
    {
        if (!_shown.Add(id)) return;
        _ids.Insert(0, id);
        Total++;
        Changes++;
    }

    public bool Has(Guid id) => _shown.Contains(id);
}
