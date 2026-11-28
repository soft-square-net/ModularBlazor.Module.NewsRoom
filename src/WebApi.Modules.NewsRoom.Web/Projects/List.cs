using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>GET /projects: the post projects the caller may see, newest first; <c>postId</c> finds a Content post's project.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapGet("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Moderate, NewsRoomPermissions.Projects,
                NewsRoomPermissions.Propose)
            .WithName("NewsRoom_ListProjects")
            .WithSummary("The post projects the caller may see, filtered by state, proposal, post or unit (recentFirst: last changed first).");

    private static async Task<Results<Ok<ProjectPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? state = null, int? proposalId = null, int? postId = null, Guid? unitId = null, int page = 1, int pageSize = 20,
        bool recentFirst = false) =>
        (await sender.Send(new ListProjectsQuery(state, proposalId, postId, unitId, page, pageSize, recentFirst), ct)).ToOkResult();
}
