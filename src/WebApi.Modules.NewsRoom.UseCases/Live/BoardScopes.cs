using soft.square.net.NewsRoom.Contracts;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Live;

/// <summary>
/// The scopes that open a unit's board: the unit's and its ancestors', so a grant on a Department covers its Sections'
/// boards. A subscription comes with no token to ask Organization with, so the path is taken from what NewsRoom has stored
/// under the unit. With nothing stored there, only a grant on the unit itself opens its board; nothing is sent to it yet.
/// </summary>
public sealed class BoardScopes(IReadRepository<Proposal> proposals, IReadRepository<PostProject> projects,
    IReadRepository<WorkflowBinding> bindings) : ILiveScopeResolver
{
    public async Task<IReadOnlyList<string>> ScopesAsync(string kind, string key, CancellationToken ct)
    {
        if (kind != NewsRoomLive.BoardKind || !Guid.TryParseExact(key, "N", out var unit)) return [];
        var id = UnitPaths.Id(unit);

        var path = (await proposals.FirstOrDefaultAsync(new AnyProposalUnderSpec(id), ct))?.UnitPath;
        if (path is null && await projects.FirstOrDefaultAsync(new AnyProjectUnderSpec(id), ct) is { } project)
            path = project.SectionPath.Contains(id, StringComparison.Ordinal) ? project.SectionPath : project.ProposalUnitPath;
        path ??= (await bindings.ListAsync(new BindingListSpec(null, null, id), ct)).FirstOrDefault()?.UnitPath;

        var end = path?.IndexOf(id, StringComparison.Ordinal) ?? -1;
        return end < 0 ? UnitScopes.For("/" + id) : UnitScopes.For(path![..(end + id.Length)]);
    }
}
