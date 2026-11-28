using System.Text.Json;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>PUT /proposals/{id}: the author changes a draft or a returned proposal (409 if it changed since).</summary>
public sealed class Edit : IEndpoint
{
    /// <summary>The request body; <c>version</c> is the version the caller read.</summary>
    public sealed record ProposalEdit(int Version, Guid UnitId, JsonElement Values, IReadOnlyList<string>? SuggestedCategories = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapPut("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Propose)
            .WithName("NewsRoom_EditProposal")
            .WithSummary("The author changes a draft or a returned proposal.");

    private static async Task<Results<Ok<ProposalDto>, ProblemHttpResult>> HandleAsync(int id, ProposalEdit body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new EditProposalCommand(id, body.Version, body.UnitId, body.Values, body.SuggestedCategories), ct)).ToOkResult();
}
