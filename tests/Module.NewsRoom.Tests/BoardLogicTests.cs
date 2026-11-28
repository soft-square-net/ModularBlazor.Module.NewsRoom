using soft.square.net.Module.NewsRoom.Model;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.Module.NewsRoom.Tests;

/// <summary>The columns of the two boards, how they are read, and how they name people.</summary>
public sealed class BoardLogicTests
{
    private static Task<(IReadOnlyList<int> Items, int Total)> Of(int[] items, int total) =>
        Task.FromResult<(IReadOnlyList<int>, int)>((items, total));

    [Fact]
    public void The_moderation_board_has_a_column_for_every_state_but_draft() =>
        Boards.Moderation.Select(c => c.State)
            .ShouldBe(Enum.GetNames<ProposalState>().Where(s => s != nameof(ProposalState.Draft)), ignoreOrder: true);

    [Fact]
    public void The_project_board_has_a_column_for_every_state() =>
        Boards.Projects.Select(c => c.State).ShouldBe(Enum.GetNames<ProjectState>(), ignoreOrder: true);

    [Fact]
    public async Task Show_more_reads_one_more_page_of_that_column_only_and_a_reload_reads_the_same_pages()
    {
        var asked = new List<(string State, int Page)>();
        var board = new BoardData<int>([new("A"), new("B", RecentFirst: true)], i => i);
        Task<(IReadOnlyList<int>, int)> Page(BoardColumnSpec column, int page)
        {
            asked.Add((column.State, page));
            return column.State == "A" ? Of([page * 10, page * 10 + 1], 5) : Of([7], 1);
        }

        await board.LoadAsync(Page);
        board.Columns[0].HasMore.ShouldBeTrue();
        board.Columns[1].HasMore.ShouldBeFalse();

        board.More("A");
        asked.Clear();
        await board.LoadAsync(Page);

        asked.ShouldBe([("A", 1), ("A", 2), ("B", 1)]);
        board.Columns[0].Items.ShouldBe([10, 11, 20, 21]);

        board.Reset();
        board.Columns.ShouldBeEmpty();
        asked.Clear();
        await board.LoadAsync(Page);
        asked.ShouldBe([("A", 1), ("B", 1)]);
    }

    [Fact]
    public async Task An_item_that_moved_to_the_next_page_between_two_reads_is_shown_once()
    {
        var board = new BoardData<int>([new("A")], i => i);
        board.More("A");

        await board.LoadAsync((_, page) => page == 1 ? Of([1, 2], 4) : Of([2, 3], 4));

        board.Columns[0].Items.ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task A_column_that_shrank_asks_for_no_page_past_its_end()
    {
        var asked = 0;
        var board = new BoardData<int>([new("A")], i => i);
        board.More("A");
        board.More("A");

        await board.LoadAsync((_, _) =>
        {
            asked++;
            return Of([1], 1);
        });

        asked.ShouldBe(1);
    }

    [Fact]
    public async Task A_slow_read_never_replaces_a_later_one()
    {
        var board = new BoardData<int>([new("A")], i => i);
        var slow = new TaskCompletionSource<(IReadOnlyList<int>, int)>();

        var first = board.LoadAsync((_, _) => slow.Task);
        (await board.LoadAsync((_, _) => Of([2], 1))).ShouldBeTrue();
        slow.SetResult(([1], 1));

        (await first).ShouldBeFalse();
        board.Columns[0].Items.ShouldBe([2]);
    }

    [Fact]
    public async Task A_read_started_before_the_filter_changed_is_dropped()
    {
        var board = new BoardData<int>([new("A")], i => i);
        var slow = new TaskCompletionSource<(IReadOnlyList<int>, int)>();

        var first = board.LoadAsync((_, _) => slow.Task);
        board.Reset();
        slow.SetResult(([1], 1));

        (await first).ShouldBeFalse();
        board.Columns.ShouldBeEmpty();
    }

    [Fact]
    public void Someone_without_a_name_gets_the_fallback_and_never_the_id()
    {
        var people = new People();
        people.Set(new Dictionary<string, string> { ["a1"] = "Mona", ["b2"] = " " });

        people.Of("a1", "Unknown user").ShouldBe("Mona");
        people.Of("b2", "Unknown user").ShouldBe("Unknown user");
        people.Of("c3", "Unknown user").ShouldBe("Unknown user");
        people.Of(null, "Unknown user").ShouldBe("Unknown user");
    }
}
