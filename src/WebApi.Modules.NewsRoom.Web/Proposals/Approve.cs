using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

/// <summary>
/// POST /proposals/{id}/approve: a moderator approves a submitted proposal into one or more posts. 200 with the approved
/// proposal and its projects, each with its draft post or why it has none yet; 400 a bad line, 409 not submitted or stale,
/// 503 when the lines cannot be checked (nothing is saved).
/// </summary>
public sealed class Approve : IEndpoint
{
    /// <summary>
    /// One post to make: its kind, the Section that produces it, and its categories (the primary one first). A category
    /// is a Taxonomies term that can be a category of several presses: <c>pressId</c> says which, when that is not clear.
    /// </summary>
    public sealed record ApprovedPost(string PostKind, Guid SectionId, IReadOnlyList<string>? Categories = null,
        int? WorkflowId = null, string? PressId = null);

    /// <summary>The request body. Without categories a post gets the proposal's suggestions.</summary>
    public sealed record Approval(int Version, IReadOnlyList<ApprovedPost> Projects, string? Note = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder proposals) =>
        proposals.MapPost("/{id:int}/approve", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_ApproveProposal")
            .WithSummary("A moderator approves a submitted proposal into one or more posts.");

    private static async Task<Results<Ok<ApprovalDto>, ProblemHttpResult>> HandleAsync(int id, Approval body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ApproveProposalCommand(id, body.Version, body.Note,
            [.. (body.Projects ?? []).Select(p => p is null ? null! : new ApprovalLine(p.PostKind, p.SectionId, p.Categories, p.WorkflowId, p.PressId))]), ct))
        .ToOkResult();
}
