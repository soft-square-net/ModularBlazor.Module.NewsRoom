using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.PostWorkflows;

/// <summary>DELETE /post-workflows/{id}?version=: takes a workflow off the list; projects that chose it keep it.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_DeletePostWorkflow")
            .WithSummary("Takes a workflow off the list.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender,
        CancellationToken ct) =>
        (await sender.Send(new DeletePostWorkflowCommand(id, version), ct)).ToNoContentResult();
}
