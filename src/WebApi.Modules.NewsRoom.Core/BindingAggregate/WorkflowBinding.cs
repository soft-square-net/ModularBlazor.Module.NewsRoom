namespace soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;

/// <summary>What a binding is for: a post kind (the main workflow) or a content kind (its sub-workflow).</summary>
public enum BindingKind
{
    Post = 0,
    Content = 1
}

/// <summary>
/// Which workflow runs for a post kind or a content kind in a unit and every unit below it, until one of those has its
/// own. NewsRoom stores the workflow definition's id as text: the workflow engine is another module.
/// </summary>
public sealed class WorkflowBinding : AggregateRoot<int>, ITenantOwned
{
    public const int KindMaxLength = 100;
    public const int DefinitionIdMaxLength = 200;
    public const int UnitPathMaxLength = ProposalAggregate.Proposal.UnitPathMaxLength;
    public const int UserIdMaxLength = 200;

    private WorkflowBinding() { } // EF Core

    public string TenantId { get; set; } = "";

    public BindingKind KindType { get; private set; }

    /// <summary>A DynamicFields field key, matched exactly: <c>post.news</c>, <c>block.video</c>.</summary>
    public string Kind { get; private set; } = "";

    public Guid UnitId { get; private set; }

    /// <summary>The unit's path, for who may change the binding; kept up to date when the unit moves.</summary>
    public string UnitPath { get; private set; } = "";

    public string DefinitionId { get; private set; } = "";

    /// <summary>Null: the latest published version of the definition.</summary>
    public int? DefinitionVersion { get; private set; }

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Bumped by every change; a concurrency token.</summary>
    public int Version { get; private set; }

    public static WorkflowBinding Create(BindingKind kindType, string kind, Guid unitId, string unitPath, string definitionId,
        int? definitionVersion, string by, DateTimeOffset now)
    {
        var name = kind?.Trim() ?? "";
        if (name.Length is 0 or > KindMaxLength) throw new DomainException($"A binding names a kind of at most {KindMaxLength} characters.");
        if (unitId == Guid.Empty || string.IsNullOrWhiteSpace(unitPath) || unitPath.Length > UnitPathMaxLength)
            throw new DomainException("A binding belongs to a unit.");
        var binding = new WorkflowBinding
        {
            KindType = kindType,
            Kind = name,
            UnitId = unitId,
            UnitPath = unitPath,
            CreatedAt = now
        };
        binding.Set(definitionId, definitionVersion, by, now);
        return binding;
    }

    /// <summary>The kind and the unit of a binding never change: only what runs for them.</summary>
    public void Set(string definitionId, int? definitionVersion, string by, DateTimeOffset now)
    {
        var id = definitionId?.Trim() ?? "";
        if (id.Length is 0 or > DefinitionIdMaxLength)
            throw new DomainException($"A binding names a workflow definition of at most {DefinitionIdMaxLength} characters.");
        if (definitionVersion is < 1) throw new DomainException("A definition version starts at 1; leave it out for the latest.");
        DefinitionId = id;
        DefinitionVersion = definitionVersion;
        UpdatedBy = by;
        UpdatedAt = now;
        Version++;
    }

    /// <summary>Organization moved a unit: a stored path at or below it follows. Not a change of the binding.</summary>
    public bool RebaseUnit(string oldPath, string newPath)
    {
        var rebased = UnitTree.Rebased(UnitPath, oldPath, newPath);
        var changed = rebased != UnitPath;
        UnitPath = rebased;
        return changed;
    }

    /// <summary>
    /// The binding that applies to a unit: among <paramref name="candidates"/> (bindings of one kind), the one on the unit
    /// itself, else on its nearest ancestor. It matches unit ids along the unit's current path, so it does not depend on
    /// the paths the bindings have stored.
    /// </summary>
    public static WorkflowBinding? Nearest(IEnumerable<WorkflowBinding> candidates, string unitPath)
    {
        var byUnit = new Dictionary<string, WorkflowBinding>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates) byUnit.TryAdd(candidate.UnitId.ToString("N"), candidate);
        foreach (var segment in UnitTree.NearestFirst(unitPath))
            if (byUnit.TryGetValue(segment, out var binding)) return binding;
        return null;
    }
}
