using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Bindings;

/// <summary>GET /bindings/resolve: the workflow that applies to a kind in a unit; 409 when nothing is bound.</summary>
public sealed class Resolve : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/resolve", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Manage)
            .WithName("NewsRoom_ResolveBinding")
            .WithSummary("The workflow that applies to a kind in a unit.");

    private static async Task<Results<Ok<BindingResolution>, ProblemHttpResult>> HandleAsync(string kindType, string kind, Guid unitId,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new ResolveBindingQuery(kindType, kind, unitId), ct)).ToOkResult();
}
