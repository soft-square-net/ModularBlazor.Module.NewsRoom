using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// The workflow reports where a project is. Idempotent: a project already in that state (at that approval) is returned
/// unchanged. <paramref name="ApprovalNumber"/> keeps a late report about an earlier approval from moving it.
/// </summary>
public sealed record ReportProjectStateCommand(Guid Id, string? State, int? ApprovalNumber, string? Reason)
    : ICommand<Result<ProjectDto>>;

public sealed class ReportProjectStateHandler(IRepository<PostProject> projects, ProjectAccess access, IProjectSaves saves,
    ProjectViews views, TimeProvider clock) : ICommandHandler<ReportProjectStateCommand, Result<ProjectDto>>
{
    /// <summary>The states a workflow may report: Approved and Killed are a moderator's decisions.</summary>
    public static IReadOnlyList<ProjectState> Reportable { get; } =
    [
        ProjectState.InProduction, ProjectState.NeedsModeration, ProjectState.ReadyForDesk, ProjectState.Scheduled,
        ProjectState.Published
    ];

    public async ValueTask<Result<ProjectDto>> Handle(ReportProjectStateCommand command, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<ProjectDto>.Unauthorized("Sign in first.");
        var wanted = Reportable.Where(s => s.ToString().Equals(command.State?.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (wanted.Count == 0)
            return Invalid("state", $"A reported state is one of: {string.Join(", ", Reportable)}.");
        var state = wanted[0];
        if (command.ApprovalNumber is not { } approval)
            return Invalid("approvalNumber", "Name the approval the report is about.");
        if (command.Reason?.Trim().Length > PostProject.ReasonMaxLength)
            return Invalid("reason", $"A reason is at most {PostProject.ReasonMaxLength} characters.");
        if (state == ProjectState.NeedsModeration && string.IsNullOrWhiteSpace(command.Reason))
            return Invalid("reason", "Say what the moderator has to correct.");

        var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(command.Id), ct);
        if (project is null || !await access.CanSeeAsync(project, ct))
            return Result<ProjectDto>.NotFound(ProjectResults.NotFoundMessage(command.Id));
        if (!await access.IsWorkflowAsync(project, ct))
            return Result<ProjectDto>.Forbidden($"This needs {NewsRoomPermissions.Workflow} on the project's Section or tenant-wide.");

        try
        {
            if (!project.Report(state, approval, command.Reason, me, clock.GetUtcNow())) return await views.OfAsync(project, ct);
        }
        catch (DomainException e)
        {
            return Result<ProjectDto>.Conflict(e.Message);
        }
        return await saves.TrySaveAsync(project, ct)
            ? await views.OfAsync(project, ct)
            : Result<ProjectDto>.Conflict(ProjectResults.Raced);
    }

    private static Result<ProjectDto> Invalid(string field, string message) =>
        Result<ProjectDto>.Invalid(new ValidationError(field, message));
}
