namespace soft.square.net.Module.NewsRoom.Model;

/// <summary>
/// One column of a board: a state, and which way its list runs. <paramref name="RecentFirst"/> is for the states a
/// newsroom has finished with, where what matters is what happened lately.
/// </summary>
public sealed record BoardColumnSpec(string State, bool RecentFirst = false);

/// <summary>What a column shows: the items read so far, and how many the state has for this reader and filter.</summary>
public sealed record BoardColumn<T>(string State, IReadOnlyList<T> Items, int Total)
{
    public bool HasMore => Items.Count < Total;
}

/// <summary>The columns of the two boards. Drafts of proposals are only their author's, so they have no column.</summary>
public static class Boards
{
    /// <summary>The cards a column reads at a time. Within the API's page size unless a deployment lowers it below this.</summary>
    public const int PageSize = 20;

    /// <summary>Waiting proposals oldest first, as the queue lists them; decided ones last changed first.</summary>
    public static IReadOnlyList<BoardColumnSpec> Moderation { get; } =
    [
        new("Submitted"),
        new("Returned", RecentFirst: true),
        new("Approved", RecentFirst: true),
        new("Cancelled", RecentFirst: true),
    ];

    /// <summary>The open states newest first, as the project list has them; the final ones last changed first.</summary>
    public static IReadOnlyList<BoardColumnSpec> Projects { get; } =
    [
        new("Approved"),
        new("InProduction"),
        new("NeedsModeration"),
        new("ReadyForDesk"),
        new("Scheduled"),
        new("Published", RecentFirst: true),
        new("Killed", RecentFirst: true),
    ];
}

/// <summary>
/// A board's columns, each read page by page from the list API with its state as the filter, so the API decides what the
/// reader sees. A reload reads again as many pages as each column shows. When reads overlap (a live message during a
/// filter change), only the latest one is kept.
/// </summary>
public sealed class BoardData<T>(IReadOnlyList<BoardColumnSpec> specs, Func<T, object> id)
{
    private readonly Dictionary<string, int> _pages = specs.ToDictionary(s => s.State, _ => 1, StringComparer.Ordinal);
    private int _reads;

    /// <summary>Empty until the first read.</summary>
    public IReadOnlyList<BoardColumn<T>> Columns { get; private set; } = [];

    /// <summary>One more page for this column at the next read.</summary>
    public void More(string state) => _pages[state]++;

    /// <summary>Back to one page a column, and nothing shown: for another filter.</summary>
    public void Reset()
    {
        foreach (var state in _pages.Keys.ToList()) _pages[state] = 1;
        Columns = [];
        _reads++;
    }

    /// <param name="page">One page of one column: its items and the state's total.</param>
    /// <returns>False when a later read (or a reset) overtook this one, whose result was dropped.</returns>
    public async Task<bool> LoadAsync(Func<BoardColumnSpec, int, Task<(IReadOnlyList<T> Items, int Total)>> page)
    {
        var mine = ++_reads;
        var columns = await Task.WhenAll(specs.Select(spec => ColumnAsync(spec, _pages[spec.State], page)));
        if (mine != _reads) return false;
        Columns = columns;
        return true;
    }

    private async Task<BoardColumn<T>> ColumnAsync(BoardColumnSpec spec, int pages,
        Func<BoardColumnSpec, int, Task<(IReadOnlyList<T> Items, int Total)>> page)
    {
        var items = new List<T>();
        // An item can move to the next page between two reads: a second copy would break the list's keys.
        var seen = new HashSet<object>();
        var total = 0;
        for (var number = 1; number <= pages; number++)
        {
            var (found, all) = await page(spec, number);
            total = all;
            items.AddRange(found.Where(item => seen.Add(id(item))));
            if (found.Count == 0 || items.Count >= total) break;
        }

        return new BoardColumn<T>(spec.State, items, total);
    }
}

/// <summary>
/// The people a board names, by user id, as the platform's user-name service answers them. Someone it does not name (not a
/// member any more, no display name, or names cannot be read just now) gets the fallback, never the id.
/// </summary>
public sealed class People
{
    private IReadOnlyDictionary<string, string> _names = new Dictionary<string, string>();

    public void Set(IReadOnlyDictionary<string, string> names) => _names = names;

    public string Of(string? userId, string unknown) =>
        userId is not null && _names.TryGetValue(userId, out var name) && !string.IsNullOrWhiteSpace(name) ? name : unknown;
}
