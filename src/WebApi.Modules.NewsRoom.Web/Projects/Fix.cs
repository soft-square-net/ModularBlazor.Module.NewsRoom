using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;

/// <summary>
/// POST /projects/{id}/fix: a moderator corrects a project in NeedsModeration (approving it again) or one without its
/// draft post. What is left out stays.
/// </summary>
public sealed class Fix : IEndpoint
{
    /// <summary>
    /// The request body: the version read, and what changes. Categories have the primary one first; <c>pressId</c> says
    /// which press they are of when they are all categories of several presses (without it the project's press is kept).
    /// </summary>
    public sealed record Correction(int Version, string? PostKind = null, Guid? SectionId = null,
        IReadOnlyList<string>? Categories = null, string? Note = null, int? WorkflowId = null, string? PressId = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder projects) =>
        projects.MapPost("/{id:guid}/fix", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_FixProject")
            .WithSummary("A moderator corrects a project's categories, Section or kind.");

    private static async Task<Results<Ok<ProjectDto>, ProblemHttpResult>> HandleAsync(Guid id, Correction body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new FixProjectCommand(id, body.Version, body.PostKind, body.SectionId, body.Categories, body.Note,
            body.WorkflowId, body.PressId), ct))
        .ToOkResult();
}
