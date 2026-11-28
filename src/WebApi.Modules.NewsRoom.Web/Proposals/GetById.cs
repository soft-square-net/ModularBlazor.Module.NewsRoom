using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>GET /proposals/{id}: one proposal, for its author, a moderator of its unit or the workflow (404 for anyone else).</summary>
public sealed class GetById : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapGet("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Propose, NewsRoomPermissions.Moderate, NewsRoomPermissions.Workflow)
            .WithName("NewsRoom_GetProposal")
            .WithSummary("One proposal with its form values.");

    private static async Task<Results<Ok<ProposalDto>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetProposalQuery(id), ct)).ToOkResult();
}
