using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>GET /projects/{id}/proposal: the proposal a project came from, for whoever may read the project.</summary>
public sealed class GetProposal : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapGet("/{id:guid}/proposal", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Workflow, NewsRoomPermissions.Moderate, NewsRoomPermissions.Projects,
                NewsRoomPermissions.Propose)
            .WithName("NewsRoom_GetProjectProposal")
            .WithSummary("The proposal a project came from, with its form values.");

    private static async Task<Results<Ok<ProposalDto>, ProblemHttpResult>> HandleAsync(Guid id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetProjectProposalQuery(id), ct)).ToOkResult();
}
