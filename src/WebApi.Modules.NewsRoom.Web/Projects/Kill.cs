using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>POST /projects/{id}/kill: a moderator stops a project before it is published.</summary>
public sealed class Kill : IEndpoint
{
    /// <summary>The request body: the version read and why (required).</summary>
    public sealed record KillDecision(int Version, string? Reason);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapPost("/{id:guid}/kill", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_KillProject")
            .WithSummary("A moderator kills a project before it is published.");

    private static async Task<Results<Ok<ProjectDto>, ProblemHttpResult>> HandleAsync(Guid id, KillDecision body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new KillProjectCommand(id, body.Version, body.Reason), ct)).ToOkResult();
}
