namespace soft.square.net.Module.NewsRoom;

/// <summary>The English text (the translation key) of each post project state the API returns.</summary>
public static class ProjectStateText
{
    public static IReadOnlyList<string> All { get; } =
        ["Approved", "InProduction", "NeedsModeration", "ReadyForDesk", "Scheduled", "Published", "Killed"];

    /// <summary>The English text (the localizer key) of a state: the names of two words are spelled apart.</summary>
    public static string Of(string state) => state switch
    {
        "InProduction" => "In production",
        "NeedsModeration" => "Needs moderation",
        "ReadyForDesk" => "Ready for desk",
        _ => state,
    };
}
