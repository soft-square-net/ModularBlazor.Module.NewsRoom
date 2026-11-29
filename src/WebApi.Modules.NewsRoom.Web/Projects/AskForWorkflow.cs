using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>POST /projects/{id}/workflow/ask: ask the workflow service again to start an approved project's workflow.</summary>
public sealed class AskForWorkflow : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapPost("/{id:guid}/workflow/ask", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_AskForProjectWorkflow")
            .WithSummary("Ask the workflow service again to start an approved project's workflow.");

    private static async Task<Results<Ok<ProjectDto>, ProblemHttpResult>> HandleAsync(Guid id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new AskForWorkflowCommand(id), ct)).ToOkResult();
}
