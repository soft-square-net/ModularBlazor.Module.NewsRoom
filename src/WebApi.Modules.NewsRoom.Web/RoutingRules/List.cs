using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.RoutingRules;

/// <summary>GET /routing-rules: every routing rule, in the order they are tried.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_ListRoutingRules")
            .WithSummary("Every routing rule, in the order they are tried.");

    private static async Task<Results<Ok<IReadOnlyList<RoutingRuleDto>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListRoutingRulesQuery(), ct)).ToOkResult();
}
