namespace SoapAndSoul.Domain.Shopping;

/// <summary>
/// The ids a paged list shows, in the order they were first shown, and how to ask for the next page. The list keeps its order
/// while the person changes things (a stock mark, a delete), but the server's order moves: a row that was toggled sits where it
/// was shown and somewhere else on the server. So the next page cannot start at "how many are shown": it starts earlier
/// by the number of local changes, takes that many more rows, and what is already shown is dropped from the answer.
/// </summary>
public sealed class PagedIds
{
    private readonly List<Guid> _ids = [];
    private readonly HashSet<Guid> _shown = [];
    private readonly HashSet<Guid> _left = [];
    private readonly HashSet<Guid> _elsewhere = [];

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
    public void Replace(IEnumerable<Guid> ids, int total)
    {
        _ids.Clear();
        _shown.Clear();
        _left.Clear();
        _elsewhere.Clear();
        Changes = 0;
        Done = false;
        Total = total;
        foreach (var id in ids) if (_shown.Add(id)) _ids.Add(id);
    }

    /// <summary>Where the next page starts, and how many rows it takes (at most <paramref name="maxTake"/>).</summary>
    public (int Skip, int Take) Next(int pageSize, int maxTake) =>
        (Math.Max(0, Present - Changes), Math.Min(maxTake, pageSize + 2 * Changes));

    /// <summary>The next page: only the ids not shown yet are added, <paramref name="total"/> is the server's.</summary>
    /// <returns>How many ids were added.</returns>
    public int Append(IEnumerable<Guid> ids, int total)
    {
        var added = 0;
        foreach (var id in ids)
        {
            if (_elsewhere.Contains(id) || !_shown.Add(id)) continue;
            _ids.Add(id);
            added++;
        }
        Total = total;
        Done = added == 0;
        return added;
    }

    /// <summary>A row was toggled and stays in the list: it may now sit elsewhere on the server.</summary>
    public void Moved() => Changes++;

    /// <summary>A shown id no longer matches (deleted, or its change takes it out of the list). It stays in place for «Повернути».</summary>
    public void Left(Guid id)
    {
        if (!_shown.Contains(id) || !_left.Add(id)) return;
        Total = Math.Max(0, Total - 1);
        Changes++;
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
