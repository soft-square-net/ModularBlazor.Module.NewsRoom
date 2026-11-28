using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>GET /proposals/mine: the caller's own proposals, newest first.</summary>
public sealed class ListMine : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapGet("/mine", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Propose)
            .WithName("NewsRoom_ListMyProposals")
            .WithSummary("The caller's own proposals, newest first, optionally in one state.");

    private static async Task<Results<Ok<ProposalPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? state = null, int page = 1, int pageSize = 20) =>
        (await sender.Send(new ListMyProposalsQuery(state, page, pageSize), ct)).ToOkResult();
}
