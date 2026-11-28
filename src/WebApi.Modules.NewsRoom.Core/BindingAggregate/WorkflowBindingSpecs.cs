namespace soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;

/// <summary>One binding, tracked (for changing it).</summary>
public sealed class BindingByIdSpec : SingleResultSpecification<WorkflowBinding>
{
    public BindingByIdSpec(int id) => Query.Where(b => b.Id == id);
}

/// <summary>The bindings of one kind, one per unit that has one, untracked.</summary>
public sealed class BindingsOfKindSpec : Specification<WorkflowBinding>
{
    public BindingsOfKindSpec(BindingKind kindType, string kind) =>
        Query.Where(b => b.KindType == kindType && b.Kind == kind).AsNoTracking();
}

/// <summary>Every binding of one type (post or content), untracked.</summary>
public sealed class BindingsOfTypeSpec : Specification<WorkflowBinding>
{
    public BindingsOfTypeSpec(BindingKind kindType) => Query.Where(b => b.KindType == kindType).AsNoTracking();
}

/// <summary>The bindings a list asks for, by kind and unit path, untracked. Who may see each is checked afterwards.</summary>
public sealed class BindingListSpec : Specification<WorkflowBinding>
{
    public BindingListSpec(BindingKind? kindType, string? kind, string? underUnitId)
    {
        if (kindType is { } type) Query.Where(b => b.KindType == type);
        if (kind is not null) Query.Where(b => b.Kind == kind);
        if (underUnitId is not null) Query.Where(b => b.UnitPath.Contains(underUnitId));
        Query.OrderBy(b => b.KindType).ThenBy(b => b.Kind).ThenBy(b => b.Id).AsNoTracking();
    }
}

/// <summary>Every binding, tracked: what a unit move rebases and compares before and after.</summary>
public sealed class AllBindingsSpec : Specification<WorkflowBinding>;
