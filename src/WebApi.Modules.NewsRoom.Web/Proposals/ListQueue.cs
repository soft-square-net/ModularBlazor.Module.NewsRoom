using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>GET /proposals/queue: the moderation queue of the units the caller moderates, oldest first.</summary>
public sealed class ListQueue : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapGet("/queue", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_ListProposalQueue")
            .WithSummary("The moderation queue: submitted proposals (or another state) of the units the caller moderates, oldest first (recentFirst: last changed first).");

    private static async Task<Results<Ok<ProposalPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? state = null, Guid? unitId = null, int page = 1, int pageSize = 20, bool recentFirst = false) =>
        (await sender.Send(new ListProposalQueueQuery(state, unitId, page, pageSize, recentFirst), ct)).ToOkResult();
}
