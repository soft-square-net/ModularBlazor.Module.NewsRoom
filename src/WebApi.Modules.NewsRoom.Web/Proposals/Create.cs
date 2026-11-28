using System.Text.Json;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>POST /proposals: start a draft in a unit (400 unknown unit, 503 when Organization cannot answer).</summary>
public sealed class Create : IEndpoint
{
    /// <summary>The request body: the unit, the <c>proposal.default</c> values (a JSON object) and the suggested categories.</summary>
    public sealed record NewProposal(Guid UnitId, JsonElement Values, IReadOnlyList<string>? SuggestedCategories = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapPost("/", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Propose)
            .WithName("NewsRoom_CreateProposal")
            .WithSummary("Start a draft proposal in a unit.");

    private static async Task<Results<Created<ProposalDto>, ProblemHttpResult>> HandleAsync(NewProposal body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateProposalCommand(body.UnitId, body.Values, body.SuggestedCategories), ct))
        .ToCreatedResult(p => $"/api/newsroom/proposals/{p.Id}");
}
