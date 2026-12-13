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
        for (var i = 0; i < 100; i++) paged.Moved();

        Assert.Equal(200, paged.Next(60, 200).Take);
        Assert.Equal(0, paged.Next(60, 200).Skip);
    }
}
