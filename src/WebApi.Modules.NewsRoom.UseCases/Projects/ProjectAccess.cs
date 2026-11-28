using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// Who may do what with a project. Its moderators are those of the proposal's unit. It is read by them, by the workflow,
/// by whoever follows projects (<see cref="NewsRoomPermissions.Projects"/>) in its Section or proposal unit, and by the
/// proposal's author. A project the caller may not see is "not found".
/// </summary>
public sealed class ProjectAccess(ProposalAccess access)
{
    public string? UserId => access.UserId;

    public Task<bool> ModeratesAsync(PostProject project, CancellationToken ct) =>
        access.HasAsync(NewsRoomPermissions.Moderate, project.ProposalUnitPath, ct);

    public Task<bool> IsWorkflowAsync(PostProject project, CancellationToken ct) =>
        access.HasAsync(NewsRoomPermissions.Workflow, project.SectionPath, ct);

    public async Task<bool> CanSeeAsync(PostProject project, CancellationToken ct) =>
        UserId == project.ProposalAuthorId
        || await IsWorkflowAsync(project, ct)
        || await ModeratesAsync(project, ct)
        || await access.HasAsync(NewsRoomPermissions.Projects, project.SectionPath, ct)
        || await access.HasAsync(NewsRoomPermissions.Projects, project.ProposalUnitPath, ct);

    /// <summary>Which projects the caller may list: null for all of them.</summary>
    public async Task<ProjectVisibility?> VisibilityAsync(CancellationToken ct)
    {
        var moderated = await access.UnitIdsAsync(NewsRoomPermissions.Moderate, ct);
        var followed = await access.UnitIdsAsync(NewsRoomPermissions.Projects, ct);
        var workflow = await access.UnitIdsAsync(NewsRoomPermissions.Workflow, ct);
        // A tenant-wide grant of any of the three covers every project.
        return moderated is null || followed is null || workflow is null
            ? null
            : new ProjectVisibility(moderated, [.. followed.Concat(workflow).Distinct(StringComparer.Ordinal)], UserId!);
    }

    /// <summary>
    /// A project the caller moderates, at <paramref name="version"/>: 404 when it does not exist or the caller may not see
    /// it, 403 when they see it but do not moderate it, 409 when it changed since.
    /// </summary>
    public async Task<Result<PostProject>> ModeratedAsync(IRepository<PostProject> projects, Guid id, int version, CancellationToken ct)
    {
        if (UserId is null) return Result<PostProject>.Unauthorized("Sign in first.");
        var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(id), ct);
        if (project is null || !await CanSeeAsync(project, ct)) return Result<PostProject>.NotFound(ProjectResults.NotFoundMessage(id));
        if (!await ModeratesAsync(project, ct))
            return Result<PostProject>.Forbidden(
                $"This needs {NewsRoomPermissions.Moderate} on unit {project.ProposalUnitId:N} or on one of its parent units.");
        return project.Version == version
            ? project
            : Result<PostProject>.Conflict(ProjectResults.StaleMessage(id, project.Version, version));
    }
}

/// <summary>The messages the project use cases share.</summary>
public static class ProjectResults
{
    public static string NotFoundMessage(Guid id) => $"Project {id} was not found.";

    public static string StaleMessage(Guid id, int current, int read) =>
        $"Project {id} is at version {current}, not {read}; reload it and try again.";

    public const string Raced = "Someone else changed the project at the same time; reload it and try again.";
}
