using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Bindings;

/// <summary>GET /bindings: the workflow bindings of the units the caller manages.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_ListBindings")
            .WithSummary("The workflow bindings of the units the caller manages.");

    private static async Task<Results<Ok<IReadOnlyList<BindingDto>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? kindType = null, string? kind = null, Guid? unitId = null) =>
        (await sender.Send(new ListBindingsQuery(kindType, kind, unitId), ct)).ToOkResult();
}
