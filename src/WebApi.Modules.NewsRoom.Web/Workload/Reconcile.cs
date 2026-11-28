using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Workload;

/// <summary>POST /workload/reconcile: reads Shifts and Content again, as the caller.</summary>
public sealed class Reconcile : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/reconcile", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Manage)
            .WithName("NewsRoom_ReconcileWorkload")
            .WithSummary("Brings the workload up to date from Shifts and Content.");

    private static async Task<Results<Ok<ReconcileReport>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct, bool prune = false) =>
        (await sender.Send(new ReconcileWorkloadCommand(prune), ct)).ToOkResult();
}
