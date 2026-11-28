using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>POST /proposals/{id}/cancel: a moderator refuses a submitted proposal for good.</summary>
public sealed class Cancel : IEndpoint
{
    /// <summary>The request body: the version the caller read and an optional note.</summary>
    public sealed record CancelDecision(int Version, string? Note = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapPost("/{id:int}/cancel", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_CancelProposal")
            .WithSummary("A moderator cancels a submitted proposal.");

    private static async Task<Results<Ok<ProposalDto>, ProblemHttpResult>> HandleAsync(int id, CancelDecision body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CancelProposalCommand(id, body.Version, body.Note), ct)).ToOkResult();
}
