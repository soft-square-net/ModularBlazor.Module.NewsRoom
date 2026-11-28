using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>GET /projects/{id}/workflow: the project's main workflow; 409 when nothing is bound.</summary>
public sealed class Workflow : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/{id:guid}/workflow", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Moderate, NewsRoomPermissions.Projects, NewsRoomPermissions.Propose)
            .WithName("NewsRoom_GetProjectWorkflow")
            .WithSummary("The project's main workflow.");

    private static async Task<Results<Ok<BindingResolution>, ProblemHttpResult>> HandleAsync(Guid id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetProjectWorkflowQuery(id), ct)).ToOkResult();
}
