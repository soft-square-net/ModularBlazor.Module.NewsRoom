namespace soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;

/// <summary>One listed workflow, tracked (for changing it).</summary>
public sealed class PostWorkflowByIdSpec : SingleResultSpecification<PostWorkflow>
{
    public PostWorkflowByIdSpec(int id) => Query.Where(w => w.Id == id);
}

/// <summary>
/// The workflows listed for one post kind, tracked: a change of the default touches the entry that had it. A tenant lists
/// few per kind.
/// </summary>
public sealed class PostWorkflowsOfKindSpec : Specification<PostWorkflow>
{
    public PostWorkflowsOfKindSpec(string postKind) => Query.Where(w => w.PostKind == postKind).OrderBy(w => w.Id);
}

/// <summary>The workflows listed for one post kind and those for any type, untracked: what a post of the kind draws on.</summary>
public sealed class PostWorkflowsForPostSpec : Specification<PostWorkflow>
{
    public PostWorkflowsForPostSpec(string postKind) =>
        Query.Where(w => w.PostKind == postKind || w.PostKind == PostWorkflow.AnyKind).OrderBy(w => w.Id).AsNoTracking();
}

/// <summary>Every listed workflow, or those of one kind, untracked. Who may see each is checked afterwards.</summary>
public sealed class PostWorkflowListSpec : Specification<PostWorkflow>
{
    public PostWorkflowListSpec(string? postKind = null)
    {
        if (postKind is not null) Query.Where(w => w.PostKind == postKind);
        Query.OrderBy(w => w.PostKind).ThenBy(w => w.PressId).ThenBy(w => w.Id).AsNoTracking();
    }
}
