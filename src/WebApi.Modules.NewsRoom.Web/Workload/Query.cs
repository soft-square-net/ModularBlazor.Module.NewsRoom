using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Workload;

/// <summary>POST /workload/query: how much open work each of these people has.</summary>
public sealed class Query : IEndpoint
{
    /// <summary>The request body: 1 to 200 users.</summary>
    public sealed record WorkloadRequest(IReadOnlyList<string> UserIds);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/query", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Manage)
            .WithName("NewsRoom_QueryWorkload")
            .WithSummary("How much open work each of these people has.");

    private static async Task<Results<Ok<WorkloadCounts>, ProblemHttpResult>> HandleAsync(WorkloadRequest body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new QueryWorkloadQuery(body.UserIds), ct)).ToOkResult();
}
