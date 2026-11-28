namespace soft.square.net.Module.NewsRoom;

/// <summary>The English text (the translation key) of each proposal state the API returns.</summary>
public static class ProposalStateText
{
    public static IReadOnlyList<string> All { get; } = ["Draft", "Submitted", "Returned", "Approved", "Cancelled"];
}
