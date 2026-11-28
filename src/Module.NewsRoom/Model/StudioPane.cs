using System.Globalization;

namespace soft.square.net.Module.NewsRoom.Model;

/// <summary>
/// What NewsRoom's pane in the ContentDesigner studio shares with it. The strings are ContentDesigner's (its
/// <c>StudioKeys</c>): NewsRoom adds the pane without referencing that module.
/// </summary>
public static class StudioPane
{
    /// <summary>The studio the pane is for.</summary>
    public const string Studio = "contentdesigner";

    /// <summary>The context key whose value is the open post's Content id.</summary>
    public const string Post = "content.post";

    /// <summary>How often the pane asks again, for whoever may not follow the project's live board.</summary>
    public static readonly TimeSpan Poll = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The open post: from what the studio gave the pane, else from the page's context (a pane can be mounted before the
    /// page has set it). Null when neither names one.
    /// </summary>
    public static int? PostId(string? given, string? onPage) =>
        int.TryParse(given ?? onPage, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
}
