using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>
/// POST /projects/{id}/workflow/choose: a moderator chooses the workflow of a project approved while none was listed.
/// A project that has one keeps it: to run another, kill the project with a reason and propose again.
/// </summary>
public sealed class ChooseWorkflow : IEndpoint
{
    /// <summary>The request body: the project's version as read, and a listed workflow of its kind and press.</summary>
    public sealed record WorkflowSelection(int Version, int WorkflowId);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapPost("/{id:guid}/workflow/choose", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_ChooseProjectWorkflow")
            .WithSummary("A moderator chooses the workflow of a project that has none.");

    private static async Task<Results<Ok<ProjectDto>, ProblemHttpResult>> HandleAsync(Guid id, WorkflowSelection body,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new ChooseProjectWorkflowCommand(id, body.Version, body.WorkflowId), ct)).ToOkResult();
}
