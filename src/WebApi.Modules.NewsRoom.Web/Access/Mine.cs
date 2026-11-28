using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Access;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Access;

/// <summary>GET /access/mine: where the caller holds each NewsRoom permission.</summary>
public sealed class Mine : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/mine", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Propose, NewsRoomPermissions.Moderate, NewsRoomPermissions.Projects,
                NewsRoomPermissions.Manage, NewsRoomPermissions.Workflow)
            .WithName("NewsRoom_GetMyAccess")
            .WithSummary("The caller's NewsRoom permissions: tenant-wide, or on which units.");

    private static async Task<Results<Ok<MyAccess>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetMyAccessQuery(), ct)).ToOkResult();
}
