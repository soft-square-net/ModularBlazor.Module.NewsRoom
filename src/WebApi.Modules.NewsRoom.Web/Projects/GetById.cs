using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>GET /projects/{id}: one post project (404 for whoever may not see it).</summary>
public sealed class GetById : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapGet("/{id:guid}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Moderate, NewsRoomPermissions.Projects,
                NewsRoomPermissions.Propose)
            .WithName("NewsRoom_GetProject")
            .WithSummary("One post project.");

    private static async Task<Results<Ok<ProjectDto>, ProblemHttpResult>> HandleAsync(Guid id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetProjectQuery(id), ct)).ToOkResult();
}
