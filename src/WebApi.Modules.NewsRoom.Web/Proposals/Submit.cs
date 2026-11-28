using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>
/// POST /proposals/{id}/submit: send to moderation after DynamicFields accepts the values (422 with <c>problems</c> when
/// it does not, 503 when it cannot answer).
/// </summary>
public sealed class Submit : IEndpoint
{
    /// <summary>The request body: the version the caller read.</summary>
    public sealed record Submission(int Version);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapPost("/{id:int}/submit", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Propose)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("NewsRoom_SubmitProposal")
            .WithSummary("The author submits the proposal to moderation; its values are checked against proposal.default first.");

    private static async Task<Results<Ok<ProposalDto>, ProblemHttpResult>> HandleAsync(int id, Submission body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SubmitProposalCommand(id, body.Version), ct)).ToOkResult();
}
