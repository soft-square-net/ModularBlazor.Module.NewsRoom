using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>POST /proposals/{id}/return: a moderator sends a submitted proposal back to its author.</summary>
public sealed class Return : IEndpoint
{
    /// <summary>The request body: the version the caller read and what the author should change (required).</summary>
    public sealed record ReturnDecision(int Version, string? Note);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapPost("/{id:int}/return", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_ReturnProposal")
            .WithSummary("A moderator returns a submitted proposal with a note.");

    private static async Task<Results<Ok<ProposalDto>, ProblemHttpResult>> HandleAsync(int id, ReturnDecision body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReturnProposalCommand(id, body.Version, body.Note), ct)).ToOkResult();
}
