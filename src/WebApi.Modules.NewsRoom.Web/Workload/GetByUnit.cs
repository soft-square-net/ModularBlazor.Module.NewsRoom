using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Workload;

/// <summary>GET /workload?unitId=: who is checked in now to the unit's shifts, least loaded first.</summary>
public sealed class GetByUnit : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Manage, NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_GetUnitWorkload")
            .WithSummary("Who is checked in now to a unit's shifts, and their open work.");

    private static async Task<Results<Ok<UnitWorkload>, ProblemHttpResult>> HandleAsync(Guid unitId, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetUnitWorkloadQuery(unitId), ct)).ToOkResult();
}
