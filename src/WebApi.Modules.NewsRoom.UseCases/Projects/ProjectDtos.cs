using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// A post project. <see cref="State"/> is Approved, InProduction, NeedsModeration, ReadyForDesk, Scheduled, Published or
/// Killed. <see cref="Categories"/> has the primary one first. <see cref="PostId"/> is null until Content has made the
/// draft: <see cref="DraftError"/> then says why, and <see cref="DraftPending"/> that a request has no known outcome yet.
/// <see cref="Version"/> goes back with a moderator's changes, <see cref="ApprovalNumber"/> with the workflow's reports.
/// <see cref="SetupError"/> says that it has no workflow, so none can start.
/// <para><see cref="PressId"/>, the chosen workflow and <see cref="EndsAt"/>, when the whole post is due, are fixed at
/// approval; all are null on a project approved before they were, whose workflow its unit's binding says.
/// <see cref="NeedsWorkflow"/>: a moderator still has to choose one.</para>
/// </summary>
public sealed record ProjectDto(Guid Id, int ProposalId, string Title, string State, string PostKind, Guid SectionId, string SectionPath,
    Guid ProposalUnitId, string ProposalUnitPath, IReadOnlyList<string> Categories, int? PostId, string? PostPublicId,
    int ApprovalNumber, string? StateReason, string ProposalAuthorId, string ApprovedBy, DateTimeOffset ApprovedAt, bool DraftPending,
    string? DraftError, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version, string? SetupError = null,
    string? PressId = null, int? WorkflowId = null, string? WorkflowDefinitionId = null, int? WorkflowDefinitionVersion = null,
    string? WorkflowName = null, string? WorkflowNameAr = null, DateTimeOffset? EndsAt = null, bool NeedsWorkflow = false,
    bool WorkflowForEveryPress = false)
{
    public static ProjectDto From(PostProject p) =>
        new(p.Id, p.ProposalId, p.Title, p.State.ToString(), p.PostKind, p.SectionId, p.SectionPath, p.ProposalUnitId,
            p.ProposalUnitPath, p.Categories, p.PostId, p.PostPublicId, p.ApprovalNumber, p.StateReason, p.ProposalAuthorId,
            p.ApprovedBy, p.ApprovedAt, p.DraftPending, p.DraftError, p.CreatedAt, p.UpdatedAt, p.Version, null,
            p.PressId, p.WorkflowId, p.WorkflowDefinitionId, p.WorkflowDefinitionVersion, p.WorkflowName, p.WorkflowNameAr,
            p.EndsAt, p.PressId is not null && p.WorkflowDefinitionId is null && p.State == ProjectState.Approved,
            p.WorkflowIsSystem);
}

/// <summary>One page of projects and the total across all pages.</summary>
public sealed record ProjectPage(IReadOnlyList<ProjectDto> Items, int Page, int PageSize, int Total);

/// <summary>An approval: the approved proposal and the projects it became, each with its draft post or why it has none yet.</summary>
public sealed record ApprovalDto(ProposalDto Proposal, IReadOnlyList<ProjectDto> Projects);
