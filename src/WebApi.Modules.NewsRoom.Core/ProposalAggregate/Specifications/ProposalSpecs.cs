using System.Linq.Expressions;

namespace soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;

/// <summary>One proposal, tracked (for changing it).</summary>
public sealed class ProposalByIdSpec : SingleResultSpecification<Proposal>
{
    public ProposalByIdSpec(int id) => Query.Where(p => p.Id == id);
}

/// <summary>
/// One page of an author's proposals, newest first, untracked. <c>CountAsync</c> with the same specification ignores the
/// paging, so it gives the total.
/// </summary>
public sealed class MyProposalsSpec : Specification<Proposal>
{
    public MyProposalsSpec(string authorId, ProposalState? state, int page, int pageSize)
    {
        Query.Where(p => p.AuthorId == authorId);
        if (state is { } wanted) Query.Where(p => p.State == wanted);
        Query.OrderByDescending(p => p.Id).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking();
    }
}

/// <summary>
/// One page of the moderation queue: the proposals in a state, oldest first, within the units the moderator may moderate.
/// </summary>
public sealed class ProposalQueueSpec : Specification<Proposal>
{
    /// <param name="state">The state to list; a draft is never listed (it is only its author's).</param>
    /// <param name="allowedUnitIds">
    /// The units (32-digit ids) whose subtree is visible; null when the whole tenant is. An empty list matches nothing.
    /// </param>
    /// <param name="underUnitId">Only this unit and the units below it (32-digit id); null: no narrowing.</param>
    /// <param name="recentFirst">The last changed first; otherwise the oldest proposal first.</param>
    public ProposalQueueSpec(ProposalState state, IReadOnlyList<string>? allowedUnitIds, string? underUnitId, int page, int pageSize,
        bool recentFirst = false)
    {
        Query.Where(p => p.State == state && p.State != ProposalState.Draft);
        if (allowedUnitIds is not null) Query.Where(UnderAnyOf(allowedUnitIds));
        if (underUnitId is not null) Query.Where(p => p.UnitPath.Contains(underUnitId));
        if (recentFirst) Query.OrderByDescending(p => p.UpdatedAt).ThenByDescending(p => p.Id);
        else Query.OrderBy(p => p.Id);
        Query.Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking();
    }

    /// <summary>
    /// <c>p.UnitPath.Contains(a) || p.UnitPath.Contains(b) || ...</c>: a unit's id is in the path of the unit and of every
    /// unit below it, and 32-digit ids cannot overlap each other across the separators.
    /// </summary>
    private static Expression<Func<Proposal, bool>> UnderAnyOf(IReadOnlyList<string> unitIds)
    {
        var proposal = Expression.Parameter(typeof(Proposal), "p");
        var path = Expression.Property(proposal, nameof(Proposal.UnitPath));
        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        Expression any = Expression.Constant(false);
        foreach (var id in unitIds)
            any = Expression.OrElse(any, Expression.Call(path, contains, Expression.Constant(id)));
        return Expression.Lambda<Func<Proposal, bool>>(any, proposal);
    }
}

/// <summary>A proposal filed with a unit on its path, untracked.</summary>
public sealed class AnyProposalUnderSpec : Specification<Proposal>
{
    public AnyProposalUnderSpec(string unitId) => Query.Where(p => p.UnitPath.Contains(unitId)).OrderBy(p => p.Id).AsNoTracking();
}

/// <summary>The proposals at or below a unit path, tracked: what a unit move rebases.</summary>
public sealed class ProposalsInUnitTreeSpec : Specification<Proposal>
{
    public ProposalsInUnitTreeSpec(string unitPath)
    {
        var below = unitPath + "/";
        Query.Where(p => p.UnitPath == unitPath || p.UnitPath.StartsWith(below));
    }
}
