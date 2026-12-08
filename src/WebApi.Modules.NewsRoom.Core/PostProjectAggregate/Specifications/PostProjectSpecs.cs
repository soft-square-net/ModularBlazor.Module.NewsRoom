using System.Linq.Expressions;

namespace soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;

/// <summary>One project, tracked (for changing it).</summary>
public sealed class ProjectByIdSpec : SingleResultSpecification<PostProject>
{
    public ProjectByIdSpec(Guid id) => Query.Where(p => p.Id == id);
}

/// <summary>The projects of one proposal, oldest first, untracked.</summary>
public sealed class ProjectsOfProposalSpec : Specification<PostProject>
{
    public ProjectsOfProposalSpec(int proposalId) => Query.Where(p => p.ProposalId == proposalId).OrderBy(p => p.CreatedAt).AsNoTracking();
}

/// <summary>The projects of a Content post, tracked: what Content's events about the post reach.</summary>
public sealed class ProjectsOfPostSpec : Specification<PostProject>
{
    public ProjectsOfPostSpec(int postId) => Query.Where(p => p.PostId == postId);
}

/// <summary>The projects that already have one of these posts.</summary>
public sealed class ProjectsOfPostsSpec : Specification<PostProject>
{
    public ProjectsOfPostsSpec(IReadOnlyList<int> postIds)
    {
        var ids = postIds.Select(i => (int?)i).ToList();
        Query.Where(p => ids.Contains(p.PostId)).AsNoTracking();
    }
}

/// <summary>The projects whose Section or proposal unit is at or below a unit path, tracked: what a unit move rebases.</summary>
public sealed class ProjectsInUnitTreeSpec : Specification<PostProject>
{
    public ProjectsInUnitTreeSpec(string unitPath)
    {
        var below = unitPath + "/";
        Query.Where(p => p.SectionPath == unitPath || p.SectionPath.StartsWith(below)
                         || p.ProposalUnitPath == unitPath || p.ProposalUnitPath.StartsWith(below));
    }
}

/// <summary>
/// The approved projects that have their draft post, so a workflow should be running for them: all of them, or those of a
/// post kind whose Section is at or below a unit. Untracked.
/// </summary>
public sealed class ProjectsAwaitingWorkflowSpec : Specification<PostProject>
{
    public ProjectsAwaitingWorkflowSpec(string? postKind = null, string? underUnitId = null)
    {
        // Only those without a press wait for a binding; the others have the workflow chosen for them.
        Query.Where(p => p.State == ProjectState.Approved && p.PostId != null && p.PressId == null);
        if (postKind is not null) Query.Where(p => p.PostKind == postKind);
        if (underUnitId is not null) Query.Where(p => p.SectionPath.Contains(underUnitId));
        Query.OrderBy(p => p.CreatedAt).AsNoTracking();
    }
}

/// <summary>A project with a unit on its Section's or proposal's path, untracked.</summary>
public sealed class AnyProjectUnderSpec : Specification<PostProject>
{
    public AnyProjectUnderSpec(string unitId) =>
        Query.Where(p => p.SectionPath.Contains(unitId) || p.ProposalUnitPath.Contains(unitId)).OrderBy(p => p.CreatedAt).AsNoTracking();
}

/// <summary>What a project list narrows to.</summary>
public sealed record ProjectFilter(ProjectState? State = null, int? ProposalId = null, int? PostId = null, string? UnderUnitId = null);

/// <summary>Whose projects a caller may list.</summary>
/// <param name="ProposalUnits">Projects of proposals in or below these units (32-digit ids): the caller moderates them.</param>
/// <param name="EitherUnits">Projects whose Section or proposal is in or below these units: the caller follows them.</param>
/// <param name="AuthorId">The caller, who sees the projects of their own proposals.</param>
public sealed record ProjectVisibility(IReadOnlyList<string> ProposalUnits, IReadOnlyList<string> EitherUnits, string AuthorId);

/// <summary>
/// One page of projects, newest first, untracked. <c>CountAsync</c> with the same specification ignores the paging, so it
/// gives the total.
/// </summary>
public sealed class ProjectListSpec : Specification<PostProject>
{
    /// <param name="visible">Null: the caller may list every project.</param>
    /// <param name="recentFirst">The last changed first; otherwise the newest project first.</param>
    public ProjectListSpec(ProjectFilter filter, ProjectVisibility? visible, int page, int pageSize, bool recentFirst = false)
    {
        if (filter.State is { } state) Query.Where(p => p.State == state);
        if (filter.ProposalId is { } proposal) Query.Where(p => p.ProposalId == proposal);
        if (filter.PostId is { } post) Query.Where(p => p.PostId == post);
        if (filter.UnderUnitId is { } unit) Query.Where(p => p.SectionPath.Contains(unit) || p.ProposalUnitPath.Contains(unit));
        if (visible is not null) Query.Where(VisibleTo(visible));
        // The ids are version 7 GUIDs, but engines order GUIDs differently, so the time orders first.
        if (recentFirst) Query.OrderByDescending(p => p.UpdatedAt).ThenByDescending(p => p.Id);
        else Query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id);
        Query.Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking();
    }

    /// <summary>
    /// One OR of substring tests, which every engine translates (see the proposal queue). Also the rows of the
    /// <c>newsroom.projects</c> lookup.
    /// </summary>
    public static Expression<Func<PostProject, bool>> VisibleTo(ProjectVisibility visible)
    {
        var author = visible.AuthorId;
        Expression<Func<PostProject, bool>> own = p => p.ProposalAuthorId == author;
        var project = own.Parameters[0];
        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        Expression Has(string property, string id) =>
            Expression.Call(Expression.Property(project, property), contains, Expression.Constant(id));

        var any = own.Body;
        foreach (var id in visible.ProposalUnits) any = Expression.OrElse(any, Has(nameof(PostProject.ProposalUnitPath), id));
        foreach (var id in visible.EitherUnits)
            any = Expression.OrElse(any, Expression.OrElse(Has(nameof(PostProject.ProposalUnitPath), id), Has(nameof(PostProject.SectionPath), id)));
        return Expression.Lambda<Func<PostProject, bool>>(any, project);
    }
}
