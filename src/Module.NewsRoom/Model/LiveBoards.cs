namespace soft.square.net.Module.NewsRoom.Model;

/// <summary>NewsRoom's live board topics, as NewsRoomLive in the contracts package names them (a test compares).</summary>
public static class LiveBoards
{
    /// <summary>The most boards one page joins: the platform limits the topics of a connection.</summary>
    public const int Most = 40;

    /// <summary>How long a page waits after a message before it reloads, so a burst reloads once.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(600);

    public static string Topic(Guid unitId) => $"newsroom:board:{unitId:N}";
}
