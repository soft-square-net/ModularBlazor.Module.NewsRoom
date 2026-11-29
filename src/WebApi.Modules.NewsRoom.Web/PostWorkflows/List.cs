using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.PostWorkflows;

/// <summary>GET /post-workflows: the listed workflows the caller may read, and where they may change them.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_ListPostWorkflows")
            .WithSummary("The workflows listed for posts, in the presses the caller manages.");

    private static async Task<Results<Ok<PostWorkflowList>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? postKind = null) =>
        (await sender.Send(new ListPostWorkflowsQuery(postKind), ct)).ToOkResult();
}
