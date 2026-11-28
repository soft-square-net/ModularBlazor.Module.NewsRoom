namespace soft.square.net.Module.NewsRoom.Model;

/// <summary>One post a moderator asks for, in an approval or a correction.</summary>
public sealed class PostLine
{
    public int Number { get; init; }
    public string Kind { get; set; } = "";
    public Guid? SectionId { get; set; }
    public List<string> Categories { get; set; } = [];

    public bool Complete => Kind.Length > 0 && SectionId is not null && Categories.Count > 0;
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
