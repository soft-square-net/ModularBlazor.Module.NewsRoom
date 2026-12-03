namespace soft.square.net.Module.NewsRoom.Model;

/// <summary>One post a moderator asks for, in an approval or a correction.</summary>
public sealed class PostLine
{
    public int Number { get; init; }
    public string Kind { get; set; } = "";
    public Guid? SectionId { get; set; }
    public List<string> Categories { get; set; } = [];

    /// <summary>The press the categories are of (a category id is a term that several presses can have); null: not known.</summary>
    public string? Press { get; set; }

    /// <summary>The listed workflow the moderator picked; null: the preselected one, when there is one.</summary>
    public int? WorkflowId { get; set; }

    /// <summary>Workflows are listed for the post, none is preselected and none is picked yet.</summary>
    public bool WorkflowMissing { get; set; }

    public bool Complete => Kind.Length > 0 && SectionId is not null && Categories.Count > 0 && !WorkflowMissing;

    /// <summary>
    /// Takes up what the post may run now: a picked workflow that is not among <paramref name="offered"/> is dropped.
    /// </summary>
    public void Offer(IReadOnlyCollection<int> offered, int? preselected)
    {
        if (WorkflowId is { } picked && !offered.Contains(picked)) WorkflowId = null;
        WorkflowMissing = offered.Count > 0 && preselected is null && WorkflowId is null;
    }

    public void Pick(int? workflow)
    {
        WorkflowId = workflow;
        if (workflow is not null) WorkflowMissing = false;
    }
}

/// <summary>A Section the API suggested (or was asked about) for a post line.</summary>
public sealed record SectionHint(Guid UnitId, IReadOnlyList<string> Matched, bool ServesEveryCategory, bool? HasBinding)
{
    public bool Serves => ServesEveryCategory || Matched.Count > 0;
}

public static class Sections
{
    /// <summary>The tenant's Sections; every unit of the tenant when none carries the type key.</summary>
    public static IReadOnlyList<UnitEntry> Of(IReadOnlyList<UnitEntry> units)
    {
        var own = units.Where(u => u.InTenant).ToList();
        var sections = own.Where(u => string.Equals(u.TypeKey, "section", StringComparison.OrdinalIgnoreCase)).ToList();
        return sections.Count > 0 ? sections : own;
    }

    /// <summary>The suggestions that serve a category, in the API's order, and then the other Sections.</summary>
    public static (IReadOnlyList<UnitEntry> Suggested, IReadOnlyList<UnitEntry> Others) Split(IReadOnlyList<UnitEntry> sections,
        IReadOnlyList<SectionHint> hints)
    {
        var byId = sections.ToDictionary(s => s.Id);
        var suggested = hints.Where(h => h.Serves && byId.ContainsKey(h.UnitId)).Select(h => byId[h.UnitId]).ToList();
        var taken = suggested.Select(s => s.Id).ToHashSet();
        return (suggested, [.. sections.Where(s => !taken.Contains(s.Id))]);
    }
}
