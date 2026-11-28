using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>DELETE /proposals/{id}?version=: the author throws away a draft.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Propose)
            .WithName("NewsRoom_DeleteProposal")
            .WithSummary("The author deletes a draft.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteProposalCommand(id, version), ct)).ToNoContentResult();
}
