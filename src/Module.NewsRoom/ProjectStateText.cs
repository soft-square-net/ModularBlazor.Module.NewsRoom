namespace soft.square.net.Module.NewsRoom;

/// <summary>The English text (the translation key) of each post project state the API returns.</summary>
public static class ProjectStateText
{
    public static IReadOnlyList<string> All { get; } =
        ["Approved", "InProduction", "NeedsModeration", "ReadyForDesk", "Scheduled", "Published", "Killed"];
}
