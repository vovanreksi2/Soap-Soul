using SoapAndSoul.Domain.Shopping;

namespace SoapAndSoul.Domain.Tests;

public class PagedIdsTests
{
    private static Guid[] Ids(int n) => [.. Enumerable.Range(1, n).Select(i => new Guid(i, 0, 0, new byte[8]))];

    /// <summary>A server list in a given order, paged the way the endpoint does.</summary>
    private static IEnumerable<Guid> Page(IReadOnlyList<Guid> server, (int Skip, int Take) next) => server.Skip(next.Skip).Take(next.Take);

    [Fact]
    public void When_nothing_changed_Then_the_next_page_starts_where_the_shown_ones_end()
    {
        var server = Ids(150);
        var paged = new PagedIds();
        paged.Replace(server.Take(60), 150);

        var next = paged.Next(60, 200);

        Assert.Equal((60, 60), next);
        paged.Append(Page(server, next), 150);
        Assert.Equal(120, paged.Ids.Count);
        Assert.True(paged.More);
    }

    [Fact]
    public void When_a_row_at_the_edge_moves_on_the_server_Then_every_row_is_shown_exactly_once()
    {
        // The row shown 60th is marked and goes to the end of the server's order, so the 61st moves up.
        var server = Ids(130).ToList();
        var paged = new PagedIds();
        paged.Replace(server.Take(60), 130);
        var marked = server[59];
        server.Remove(marked);
        server.Add(marked);
        paged.Moved();

        while (paged.More)
        {
            var added = paged.Append(Page(server, paged.Next(60, 200)), 130);
            if (added == 0) break;
        }

        Assert.Equal(130, paged.Ids.Count);
        Assert.Equal(130, paged.Ids.Distinct().Count());
        Assert.False(paged.More);
    }

    [Fact]
    public void When_a_row_from_the_top_moves_far_down_Then_the_rows_it_passed_are_still_reached()
    {
        var server = Ids(200).ToList();
        var paged = new PagedIds();
        paged.Replace(server.Take(60), 200);
        var marked = server[0];
        server.RemoveAt(0);
        server.Add(marked);
        paged.Moved();

        for (var i = 0; i < 10 && paged.More; i++) paged.Append(Page(server, paged.Next(60, 200)), 200);

        Assert.Equal(200, paged.Ids.Count);
        Assert.False(paged.More);
    }

    [Fact]
    public void When_a_shown_row_is_deleted_Then_the_total_drops_and_the_list_ends_without_a_missing_row()
    {
        var server = Ids(70).ToList();
        var paged = new PagedIds();
        paged.Replace(server.Take(60), 70);
        var deleted = server[10];
        server.Remove(deleted);
        paged.Left(deleted);

        Assert.Equal(69, paged.Total);
        Assert.True(paged.More);
        paged.Append(Page(server, paged.Next(60, 200)), 69);

        Assert.Equal(69, paged.Present);
        Assert.False(paged.More);
        Assert.Equal(69, paged.Ids.Except([deleted]).Count());
    }

    [Fact]
    public void When_the_deleted_row_is_the_last_of_a_short_list_Then_there_is_no_more()
    {
        var server = Ids(61).ToList();
        var paged = new PagedIds();
        paged.Replace(server.Take(60), 61);
        paged.Left(server[3]);
        server.RemoveAt(3);

        paged.Append(Page(server, paged.Next(60, 200)), 60);

        Assert.False(paged.More);
        Assert.Equal(60, paged.Present);
    }

    [Fact]
    public void When_a_deleted_row_is_restored_Then_it_counts_again_in_place()
    {
        var paged = new PagedIds();
        var ids = Ids(5);
        paged.Replace(ids, 5);

        paged.Left(ids[2]);
        paged.Returned(ids[2]);

        Assert.Equal(5, paged.Total);
        Assert.Equal(5, paged.Present);
        Assert.Equal(ids, paged.Ids);
        Assert.False(paged.More);
    }

    [Fact]
    public void When_a_page_brings_nothing_new_Then_more_is_off_even_if_the_total_says_otherwise()
    {
        var paged = new PagedIds();
        paged.Replace(Ids(3), 10);

        paged.Append(Ids(3), 10);
        Assert.True(paged.More); // it moved on: the next window is asked
        paged.Append([], 10);

        Assert.False(paged.More);
    }

    [Fact]
    public void When_a_new_row_is_added_Then_it_is_on_top_and_counted_once()
    {
        var paged = new PagedIds();
        paged.Replace(Ids(2), 2);
        var created = Guid.NewGuid();

        paged.Added(created);
        paged.Added(created);

        Assert.Equal(created, paged.Ids[0]);
        Assert.Equal(3, paged.Total);
        Assert.Equal(1, paged.Changes);
    }

    [Fact]
    public void When_many_rows_changed_Then_the_page_is_capped()
    {
        var paged = new PagedIds();
        paged.Replace(Ids(60), 500);
        for (var i = 0; i < 200; i++) paged.Moved();

        Assert.Equal(200, paged.Next(60, 200).Take);
        Assert.Equal(0, paged.Next(60, 200).Skip);
    }

    [Fact]
    public void When_a_row_of_one_list_moves_to_another_Then_neither_list_loses_or_repeats_a_row()
    {
        // «Можна замовити» shows its first 60 of 130; the 60th is marked and joins «Треба замовити» (100 rows, 60 shown),
        // where the name order puts it far down, so a later page of that list will bring it.
        var orderable = Ids(130).ToList();
        var toOrder = Enumerable.Range(1001, 100).Select(i => new Guid(i, 0, 0, new byte[8])).ToList();
        var from = new PagedIds();
        var to = new PagedIds();
        from.Replace(orderable.Take(60), 130);
        to.Replace(toOrder.Take(60), 100);
        var marked = orderable[59];

        from.Track(marked, false);
        to.Track(marked, true);
        orderable.Remove(marked);
        toOrder.Insert(70, marked);

        Assert.Equal(129, from.Total);
        Assert.Equal(101, to.Total);
        Assert.Contains(marked, from.Ids); // the row stays where it was shown
        while (from.More && from.Append(Page(orderable, from.Next(60, 200)), 129) > 0) { }
        while (to.More && to.Append(Page(toOrder, to.Next(60, 200)), 101) > 0) { }

        Assert.Equal(129, from.Present);
        Assert.Equal(from.Ids.Count, from.Ids.Distinct().Count());
        Assert.DoesNotContain(marked, to.Ids);
        Assert.Equal(100, to.Ids.Count);
        Assert.Equal(to.Ids.Count, to.Ids.Distinct().Count());
        Assert.False(to.More);
    }

    [Fact]
    public void When_a_row_arrives_and_departs_again_Then_the_total_is_back()
    {
        var paged = new PagedIds();
        paged.Replace(Ids(3), 3);
        var guest = Guid.NewGuid();

        paged.Track(guest, true);
        paged.Track(guest, true);
        Assert.Equal(4, paged.Total);
        paged.Track(guest, false);
        paged.Track(guest, false);

        Assert.Equal(3, paged.Total);
        Assert.False(paged.More);
    }

    [Fact]
    public void When_a_shown_row_is_tracked_Then_it_leaves_and_returns()
    {
        var paged = new PagedIds();
        var ids = Ids(3);
        paged.Replace(ids, 3);

        paged.Track(ids[1], false);
        Assert.Equal(2, paged.Total);
        paged.Track(ids[1], true);

        Assert.Equal(3, paged.Total);
        Assert.Equal(3, paged.Present);
    }

    [Fact]
    public void When_another_list_already_shows_a_row_Then_it_is_counted_here_but_not_drawn_twice()
    {
        var ids = Ids(4);
        var other = new PagedIds();
        other.Replace([ids[1]], 1);
        var paged = new PagedIds();

        paged.Replace(ids.Take(3), 3, other.Has);

        Assert.Equal([ids[0], ids[2]], paged.Ids);
        Assert.Equal(3, paged.Total);
        paged.Track(ids[1], false); // it belongs to the other list after all
        Assert.Equal(2, paged.Total);
        Assert.False(paged.More);

        paged.Append([ids[1], ids[3]], 3, other.Has);
        Assert.DoesNotContain(ids[1], paged.Ids);
        Assert.Contains(ids[3], paged.Ids);
    }

    [Fact]
    public void When_a_page_lists_a_row_that_arrived_here_Then_the_page_does_not_draw_it()
    {
        var paged = new PagedIds();
        var ids = Ids(6);
        paged.Replace(ids.Take(2), 5);
        paged.Track(ids[3], true); // arrived from another list

        var next = paged.Next(60, 200);
        paged.Append(Page(ids, next), 6);

        Assert.Equal([ids[0], ids[1], ids[2], ids[4], ids[5]], paged.Ids);
        Assert.Equal(6, paged.Total);
        Assert.False(paged.More);
    }

    [Fact]
    public void When_hundreds_of_rows_leave_and_return_Then_the_next_pages_still_reach_every_row()
    {
        // A group of 200-row pages with 2400 rows: 300 shown rows are marked away and 150 of them brought back; marks in other
        // groups (arrivals and departures here) do not move the window.
        var server = Ids(2400).ToList();
        var paged = new PagedIds();
        paged.Replace(server.Take(200), 2400);
        var gone = server.Take(300).Where((_, i) => i % 2 == 0).ToList();
        foreach (var id in gone) { paged.Left(id); server.Remove(id); }
        foreach (var id in gone.Take(75)) { paged.Returned(id); } // «Повернути»: back on the server too
        server = [.. server.Concat(gone.Take(75)).OrderBy(i => i)];
        for (var i = 0; i < 400; i++) { var guest = new Guid(9000 + i, 0, 0, new byte[8]); paged.Track(guest, true); paged.Track(guest, false); }
        var total = server.Count;

        for (var i = 0; i < 100 && paged.More; i++) paged.Append(Page(server, paged.Next(200, 200)), total);

        var shown = paged.Ids.Except(gone.Skip(75)).ToList();
        Assert.Equal(server.Count, shown.Count);
        Assert.Equal(server.Count, shown.Distinct().Count());
        Assert.False(paged.More);
    }

    [Fact]
    public void When_more_rows_left_than_one_window_can_cover_Then_the_windows_walk_on_and_reach_every_row()
    {
        // 500 rows shown, 300 of them marked away: the window would have to start 300 earlier but takes 200 at most.
        var server = Ids(1000).ToList();
        var paged = new PagedIds();
        paged.Replace(server.Take(500), 1000);
        foreach (var id in server.Take(300).ToList()) { paged.Left(id); server.Remove(id); }

        for (var i = 0; i < 50 && paged.More; i++) paged.Append(Page(server, paged.Next(60, 200)), server.Count);

        Assert.Equal(server.Count, paged.Ids.Intersect(server).Count());
        Assert.False(paged.More);
    }

    [Fact]
    public void When_a_window_is_empty_Then_the_list_ends_even_if_the_total_says_otherwise()
    {
        var paged = new PagedIds();
        paged.Replace(Ids(5), 10);

        paged.Append([], 10);

        Assert.False(paged.More);
    }

    [Fact]
    public void When_a_mark_is_saved_while_a_page_is_on_its_way_Then_the_local_total_stays()
    {
        var server = Ids(100).ToList();
        var paged = new PagedIds();
        paged.Replace(server.Take(60), 100);
        var next = paged.Next(60, 200);
        paged.Left(server[3]); // saved after the server read its total

        paged.Append(Page(server, next), 100);

        Assert.Equal(99, paged.Total);
    }
}
