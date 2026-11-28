using System.Globalization;

namespace soft.square.net.NewsRoom.Contracts;

/// <summary>
/// Data of <c>newsroom.project-approved.v1</c> and <c>newsroom.project-reapproved.v1</c>.
/// <para><c>project-approved</c> is published once per project, when it is ready for its workflow: approved, with its draft
/// post in Content. <c>project-reapproved</c> follows each time a moderator answers NeedsModeration
/// (<see cref="ApprovalNumber"/> 2, 3, ...).</para>
/// </summary>
/// <param name="Version">The project's version after the change.</param>
/// <param name="ApprovalNumber">The approval a workflow's state reports must name.</param>
/// <param name="PostKind">A DynamicFields root post field key.</param>
/// <param name="SectionId">The Section that produces the post: the unit the workflow checks and puts the post in.</param>
/// <param name="Categories">Content category ids, the primary one first.</param>
/// <param name="AuthorId">The proposal's author.</param>
public sealed record ProjectApproved(Guid ProjectId, int ProposalId, int Version, int ApprovalNumber, int PostId, string PostPublicId,
    string PostKind, Guid SectionId, string SectionPath, IReadOnlyList<string> Categories, string Title, string AuthorId,
    Guid ProposalUnitId, string ProposalUnitPath, string ApprovedBy, DateTimeOffset ApprovedAt, string? Note);

/// <summary>Data of <c>newsroom.project-state-changed.v1</c>: every change of state, the project's creation included.</summary>
/// <param name="PreviousState">One of <see cref="ProjectStates"/>; null when the project was just created.</param>
/// <param name="State">One of <see cref="ProjectStates"/>.</param>
/// <param name="PostId">Null only while the draft post does not exist yet.</param>
public sealed record ProjectStateChanged(Guid ProjectId, int ProposalId, int Version, int ApprovalNumber, string? PreviousState,
    string State, int? PostId, string PostKind, Guid SectionId, string SectionPath, string Title, string ChangedBy, string? Reason,
    DateTimeOffset ChangedAt);

/// <summary>Data of <c>newsroom.project-details-changed.v1</c>: the project now.</summary>
public sealed record ProjectDetailsChanged(Guid ProjectId, int ProposalId, int Version, int ApprovalNumber, string State, int? PostId,
    string PostKind, Guid SectionId, string SectionPath, IReadOnlyList<string> Categories, string Title, DateTimeOffset ChangedAt);

/// <summary>The values of a post project's state.</summary>
public static class ProjectStates
{
    public const string Approved = "Approved";
    public const string InProduction = "InProduction";
    public const string NeedsModeration = "NeedsModeration";
    public const string ReadyForDesk = "ReadyForDesk";
    public const string Scheduled = "Scheduled";
    public const string Published = "Published";
    public const string Killed = "Killed";

    public static IReadOnlyList<string> All { get; } =
        [Approved, InProduction, NeedsModeration, ReadyForDesk, Scheduled, Published, Killed];
}

/// <summary>
/// NewsRoom's work items, as the platform's work-item events name them: every post project,
/// <c>newsroom:project:{projectId}</c>. Its state is one of <see cref="ProjectStates"/>; its assignee is the Section
/// (<c>unit:{32-digit id}</c>).
/// </summary>
public static class NewsRoomWorkItems
{
    /// <summary>The owning module (<c>WorkItemRef.Module</c>).</summary>
    public const string Module = NewsRoomEventTypes.Source;

    /// <summary>A post project (<c>WorkItemRef.Type</c>); its id is the project's GUID in "D" format.</summary>
    public const string Project = "project";

    /// <summary><c>newsroom:project:{id}</c>.</summary>
    public static string RefOf(Guid projectId) => $"{Module}:{Project}:{projectId.ToString("D", CultureInfo.InvariantCulture)}";

    /// <summary>The project id of a <c>newsroom:project:{id}</c> reference, or null when it is not one.</summary>
    public static Guid? ProjectIdOf(string? reference) =>
        reference is not null && reference.StartsWith($"{Module}:{Project}:", StringComparison.Ordinal)
        && Guid.TryParse(reference.AsSpan(Module.Length + Project.Length + 2), out var id)
            ? id
            : null;
}
