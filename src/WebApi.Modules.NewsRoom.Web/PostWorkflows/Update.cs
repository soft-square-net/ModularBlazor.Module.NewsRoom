using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.PostWorkflows;

/// <summary>
/// PUT /post-workflows/{id}: changes an entry, and whether it is the default of its kind and press. Saving one converted
/// from a unit binding says that it was checked, so posts can choose it. Projects approved before keep what they chose.
/// </summary>
public sealed class Update : IEndpoint
{
    /// <summary>The request body; <c>Version</c> is the entry's as the caller read it.</summary>
    public sealed record PostWorkflowChange(int Version, string DefinitionId, int DefinitionVersion, string Name,
        string? NameAr = null, bool IsDefault = false);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_UpdatePostWorkflow")
            .WithSummary("Changes a listed workflow.");

    private static async Task<Results<Ok<PostWorkflowDto>, ProblemHttpResult>> HandleAsync(int id, PostWorkflowChange body,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdatePostWorkflowCommand(id, body.Version, body.DefinitionId, body.DefinitionVersion, body.Name,
            body.NameAr, body.IsDefault), ct)).ToOkResult();
}
