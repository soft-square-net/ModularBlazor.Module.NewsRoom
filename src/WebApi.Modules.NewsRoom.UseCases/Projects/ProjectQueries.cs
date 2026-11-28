using Microsoft.Extensions.Options;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>One project.</summary>
public sealed record GetProjectQuery(Guid Id) : IQuery<Result<ProjectDto>>;

/// <summary>The proposal a project came from, with its form values, for whoever may read the project.</summary>
public sealed record GetProjectProposalQuery(Guid Id) : IQuery<Result<ProposalDto>>;

/// <summary>
/// One page of the projects the caller may see, newest first; with <c>RecentFirst</c>, the last changed first.
/// </summary>
public sealed record ListProjectsQuery(string? State = null, int? ProposalId = null, int? PostId = null, Guid? UnitId = null,
    int Page = 1, int PageSize = 20, bool RecentFirst = false) : IQuery<Result<ProjectPage>>;

public sealed class GetProjectHandler(IReadRepository<PostProject> projects, ProjectAccess access, ProjectViews views)
    : IQueryHandler<GetProjectQuery, Result<ProjectDto>>
{
    public async ValueTask<Result<ProjectDto>> Handle(GetProjectQuery query, CancellationToken ct) =>
        await projects.FirstOrDefaultAsync(new ProjectByIdSpec(query.Id), ct) is { } project && await access.CanSeeAsync(project, ct)
            ? await views.OfAsync(project, ct)
            : Result<ProjectDto>.NotFound(ProjectResults.NotFoundMessage(query.Id));
}

public sealed class GetProjectProposalHandler(IReadRepository<PostProject> projects, IReadRepository<Proposal> proposals,
    ProjectAccess access) : IQueryHandler<GetProjectProposalQuery, Result<ProposalDto>>
{
    public async ValueTask<Result<ProposalDto>> Handle(GetProjectProposalQuery query, CancellationToken ct)
    {
        var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(query.Id), ct);
        if (project is null || !await access.CanSeeAsync(project, ct))
            return Result<ProposalDto>.NotFound(ProjectResults.NotFoundMessage(query.Id));
        return await proposals.FirstOrDefaultAsync(new ProposalByIdSpec(project.ProposalId), ct) is { } proposal
            ? ProposalDto.From(proposal)
            : Result<ProposalDto>.NotFound(ProposalResults.NotFoundMessage(project.ProposalId));
    }
}

public sealed class ListProjectsHandler(IReadRepository<PostProject> projects, ProjectAccess access, ProjectViews views,
    IOptions<NewsRoomOptions> options)
    : IQueryHandler<ListProjectsQuery, Result<ProjectPage>>
{
    public async ValueTask<Result<ProjectPage>> Handle(ListProjectsQuery query, CancellationToken ct)
    {
        if (access.UserId is null) return Result<ProjectPage>.Unauthorized("Sign in first.");
        var paging = ProposalResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<ProjectPage>();

        ProjectState? state = null;
        if (!string.IsNullOrWhiteSpace(query.State))
        {
            var name = Enum.GetNames<ProjectState>().FirstOrDefault(n => n.Equals(query.State.Trim(), StringComparison.OrdinalIgnoreCase));
            if (name is null)
                return Result<ProjectPage>.Invalid(new ValidationError("state",
                    $"A state is one of: {string.Join(", ", Enum.GetNames<ProjectState>())}."));
            state = Enum.Parse<ProjectState>(name);
        }

        var filter = new ProjectFilter(state, query.ProposalId, query.PostId, query.UnitId is { } unit ? UnitPaths.Id(unit) : null);
        var spec = new ProjectListSpec(filter, await access.VisibilityAsync(ct), query.Page, query.PageSize, query.RecentFirst);
        var items = await projects.ListAsync(spec, ct);
        var total = await projects.CountAsync(spec, ct); // counts without the paging
        return new ProjectPage(await views.OfAsync(items, ct), query.Page, query.PageSize, total);
    }
}
