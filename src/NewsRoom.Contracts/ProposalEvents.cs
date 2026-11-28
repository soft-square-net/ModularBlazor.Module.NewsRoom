using System.Globalization;

namespace soft.square.net.NewsRoom.Contracts;

/// <summary>
/// The integration events NewsRoom publishes (envelope source <c>newsroom</c>; data camelCase JSON). The subject of a
/// proposal's events is <c>proposal:{id}</c> and the envelope's unit path is the proposal's unit; a project's events have
/// <c>project:{id}</c> (work-item events: <c>newsroom:project:{id}</c>) and the Section's path. Every event is written
/// to the outbox in the save that makes the change, so none is sent for a change that was rolled back.
/// <para>A published version never changes its data: a change is a new <c>v2</c> type next to it.</para>
/// </summary>
public static class NewsRoomEventTypes
{
    public const string Source = "newsroom";

    /// <summary><see cref="ProposalSubmitted"/>: an author submitted a proposal, the first time or after a return.</summary>
    public const string ProposalSubmitted = "newsroom.proposal-submitted.v1";

    /// <summary><see cref="ProposalDecided"/>: a moderator approved, cancelled or returned a submitted proposal.</summary>
    public const string ProposalDecided = "newsroom.proposal-decided.v1";

    /// <summary><see cref="Contracts.ProjectApproved"/>: a post project is approved and has its draft post; once per project.</summary>
    public const string ProjectApproved = "newsroom.project-approved.v1";

    /// <summary><see cref="Contracts.ProjectApproved"/>: a moderator approved a project again after NeedsModeration.</summary>
    public const string ProjectReapproved = "newsroom.project-reapproved.v1";

    /// <summary><see cref="Contracts.ProjectStateChanged"/>: a post project was created or changed state.</summary>
    public const string ProjectStateChanged = "newsroom.project-state-changed.v1";

    /// <summary>
    /// <see cref="Contracts.ProjectApproved"/>: a project that waited for a workflow binding has one now (a binding was
    /// created, or its unit moved under one). Start its workflow as on <see cref="ProjectApproved"/>.
    /// </summary>
    public const string ProjectBindingAvailable = "newsroom.project-binding-available.v1";

    /// <summary>
    /// <see cref="Contracts.ProjectDetailsChanged"/>: a project's kind, Section or categories changed without a change of
    /// state.
    /// </summary>
    public const string ProjectDetailsChanged = "newsroom.project-details-changed.v1";

    /// <summary>The platform's <c>WorkItemAssigned</c>: a project got its Section, or another one.</summary>
    public const string WorkItemAssigned = "newsroom.work-item-assigned.v1";

    /// <summary>The platform's <c>WorkItemStateChanged</c>: a project moved to another state.</summary>
    public const string WorkItemStateChanged = "newsroom.work-item-state-changed.v1";

    /// <summary>Every type NewsRoom publishes.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        ProposalSubmitted, ProposalDecided, ProjectApproved, ProjectReapproved, ProjectStateChanged, ProjectBindingAvailable,
        ProjectDetailsChanged, WorkItemAssigned, WorkItemStateChanged
    ];

    /// <summary><c>project:{projectId}</c>: the subject of the <c>newsroom.project-*</c> events.</summary>
    public static string ProjectSubject(Guid projectId) => $"project:{projectId.ToString("D", CultureInfo.InvariantCulture)}";

    /// <summary><c>proposal:{proposalId}</c>.</summary>
    public static string ProposalSubject(int proposalId) => $"proposal:{proposalId.ToString(CultureInfo.InvariantCulture)}";
}

/// <summary>
/// Data of <c>newsroom.proposal-submitted.v1</c>. The form values are not in the event: read the proposal
/// (<c>GET /api/newsroom/proposals/{id}</c>) for them.
/// </summary>
/// <param name="Version">The proposal's version after the submission.</param>
/// <param name="FormVersion">The published version of <c>proposal.default</c> the values were validated against.</param>
/// <param name="Resubmitted">True when a moderator had returned it before.</param>
public sealed record ProposalSubmitted(int ProposalId, int Version, string Title, string AuthorId, Guid UnitId, string UnitPath,
    IReadOnlyList<string> SuggestedCategories, int FormVersion, bool Resubmitted, DateTimeOffset SubmittedAt);

/// <summary>Data of <c>newsroom.proposal-decided.v1</c>.</summary>
/// <param name="Version">The proposal's version after the decision.</param>
/// <param name="Decision">One of <see cref="ProposalDecisions"/>.</param>
/// <param name="Note">The moderator's note: always there for a return, optional otherwise.</param>
public sealed record ProposalDecided(int ProposalId, int Version, string Decision, string Title, string AuthorId, Guid UnitId,
    string UnitPath, IReadOnlyList<string> SuggestedCategories, string DecidedBy, string? Note, DateTimeOffset DecidedAt);

/// <summary>The values of <see cref="ProposalDecided.Decision"/>.</summary>
public static class ProposalDecisions
{
    /// <summary>Approved into one or more post projects.</summary>
    public const string Approved = "approved";

    /// <summary>Refused for good.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>Sent back to the author, who may change it and submit it again.</summary>
    public const string Returned = "returned";
}
