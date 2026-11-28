using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.RoutingRules;

/// <summary>DELETE /routing-rules/{id}?version=: removes a routing rule.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_DeleteRoutingRule")
            .WithSummary("Removes a routing rule.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteRoutingRuleCommand(id, version), ct)).ToNoContentResult();
}
