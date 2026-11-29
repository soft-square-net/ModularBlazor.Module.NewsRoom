using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.PostWorkflows;

/// <summary>POST /post-workflows: lists an exact version of a workflow for a post kind, for every press or one press.</summary>
public sealed class Create : IEndpoint
{
    /// <summary>The request body. Without a press id it is listed for every press.</summary>
    public sealed record NewPostWorkflow(string PostKind, string DefinitionId, int DefinitionVersion, string Name,
        string? PressId = null, string? NameAr = null, bool IsDefault = false);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_CreatePostWorkflow")
            .WithSummary("Lists a workflow for a post kind.");

    private static async Task<Results<Created<PostWorkflowDto>, ProblemHttpResult>> HandleAsync(NewPostWorkflow body,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreatePostWorkflowCommand(body.PostKind, body.PressId, body.DefinitionId, body.DefinitionVersion,
            body.Name, body.NameAr, body.IsDefault), ct))
        .ToCreatedResult(w => $"/api/newsroom/post-workflows/{w.Id}");
}
