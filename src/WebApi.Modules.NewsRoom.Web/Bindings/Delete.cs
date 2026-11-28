using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Bindings;

/// <summary>DELETE /bindings/{id}?version=: removes a binding; the unit then takes its parents'.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_DeleteBinding")
            .WithSummary("Removes a workflow binding.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteBindingCommand(id, version), ct)).ToNoContentResult();
}
