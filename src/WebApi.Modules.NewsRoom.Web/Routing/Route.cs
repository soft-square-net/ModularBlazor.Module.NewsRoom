using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Routing;

/// <summary>POST /routing/route: the unit that makes a content of a kind; all null when no rule leads to one.</summary>
public sealed class Route : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record RouteRequest(string ContentKind, IReadOnlyList<string>? Categories = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/route", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Manage)
            .WithName("NewsRoom_RouteContent")
            .WithSummary("The unit that makes a content of a kind.");

    private static async Task<Results<Ok<RouteResult>, ProblemHttpResult>> HandleAsync(RouteRequest body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RouteContentQuery(body.ContentKind, body.Categories), ct)).ToOkResult();
}
