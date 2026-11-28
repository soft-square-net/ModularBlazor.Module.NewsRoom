using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.RoutingRules;

/// <summary>POST /routing-rules: sends a content kind to a unit or to a unit with a tag.</summary>
public sealed class Create : IEndpoint
{
    /// <summary>The request body: exactly one of the unit and the tag.</summary>
    public sealed record NewRule(string ContentKind, Guid? UnitId = null, string? UnitTag = null, int Order = 0);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_CreateRoutingRule")
            .WithSummary("Sends a content kind to a unit or a unit tag.");

    private static async Task<Results<Created<RoutingRuleDto>, ProblemHttpResult>> HandleAsync(NewRule body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateRoutingRuleCommand(body.ContentKind, body.UnitId, body.UnitTag, body.Order), ct))
        .ToCreatedResult(r => $"/api/newsroom/routing-rules/{r.Id}");
}
