using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>
/// POST /projects/{id}/draft: a moderator asks again for a project's missing draft post. Safe to repeat: no second post is
/// made. 200 with the project and its post; 409 refused by Content or busy; 503 when the outcome is unknown or a service is
/// down (retry later).
/// </summary>
public sealed class Draft : IEndpoint
{
    /// <summary>
    /// The request body: the version read. <see cref="AbandonEarlier"/> states that another user's request of unknown
    /// outcome made no post.
    /// </summary>
    public sealed record DraftRequest(int Version, bool AbandonEarlier = false);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapPost("/{id:guid}/draft", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_DraftProjectPost")
            .WithSummary("Make a project's missing draft post.");

    private static async Task<Results<Ok<ProjectDto>, ProblemHttpResult>> HandleAsync(Guid id, DraftRequest body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DraftProjectPostCommand(id, body.Version, body.AbandonEarlier), ct)).ToOkResult();
}
