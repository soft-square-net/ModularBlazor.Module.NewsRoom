using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.RoutingRules;

/// <summary>PUT /routing-rules/{id}: changes a routing rule.</summary>
public sealed class Update : IEndpoint
{
    /// <summary>The request body; <c>Version</c> is the rule's as the caller read it.</summary>
    public sealed record RuleChange(int Version, string ContentKind, Guid? UnitId = null, string? UnitTag = null, int Order = 0);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_UpdateRoutingRule")
            .WithSummary("Changes a routing rule.");

    private static async Task<Results<Ok<RoutingRuleDto>, ProblemHttpResult>> HandleAsync(int id, RuleChange body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateRoutingRuleCommand(id, body.Version, body.ContentKind, body.UnitId, body.UnitTag, body.Order), ct))
        .ToOkResult();
}
