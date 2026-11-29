using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.PostWorkflows;

/// <summary>GET /post-workflows/choices: what a post of a kind and press may run, and which is the default.</summary>
public sealed class Choices : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/choices", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate, NewsRoomPermissions.Manage)
            .WithName("NewsRoom_ListWorkflowChoices")
            .WithSummary("The workflows a post of a kind and press may run.");

    private static async Task<Results<Ok<WorkflowOptionsDto>, ProblemHttpResult>> HandleAsync(string postKind, string pressId,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetWorkflowOptionsQuery(postKind, pressId), ct)).ToOkResult();
}
