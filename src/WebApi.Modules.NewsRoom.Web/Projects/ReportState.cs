using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>
/// POST /projects/{id}/state: the workflow reports a project's state. 200 also when it is already there (nothing changes);
/// 400 a bad report, 404, 403, 409 a transition the state does not allow, an earlier approval, or a lost race.
/// </summary>
public sealed class ReportState : IEndpoint
{
    /// <summary>
    /// The request body: InProduction, NeedsModeration, ReadyForDesk, Scheduled or Published; the approval it is about; and
    /// a reason (required for NeedsModeration).
    /// </summary>
    public sealed record StateReport(string State, int? ApprovalNumber, string? Reason = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapPost("/{id:guid}/state", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow)
            .WithName("NewsRoom_ReportProjectState")
            .WithSummary("The workflow reports a project's state.");

    private static async Task<Results<Ok<ProjectDto>, ProblemHttpResult>> HandleAsync(Guid id, StateReport body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReportProjectStateCommand(id, body.State, body.ApprovalNumber, body.Reason), ct)).ToOkResult();
}
