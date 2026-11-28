namespace soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;

/// <summary>What a project was when it raised an event, so a later change in the same unit of work does not alter it.</summary>
public sealed record ProjectSnapshot(Guid ProjectId, int ProposalId, int Version, int ApprovalNumber, ProjectState State, int? PostId,
    string? PostPublicId, string PostKind, Guid SectionId, string SectionPath, IReadOnlyList<string> Categories, string Title,
    string ProposalAuthorId, Guid ProposalUnitId, string ProposalUnitPath, string ApprovedBy, DateTimeOffset ApprovedAt,
    string? ApprovalNote);

/// <summary>The state changed, or the project was created (<see cref="Previous"/> null). Handled in the same save (the outbox).</summary>
public sealed record ProjectStateWasChanged(ProjectSnapshot Project, ProjectState? Previous, string By, string? Reason, DateTimeOffset At)
    : IDomainEvent;

/// <summary>
/// The kind, Section or categories changed while the state stayed (a correction before the draft, or Content's category
/// change): no other event tells about it.
/// </summary>
public sealed record ProjectDetailsWereChanged(ProjectSnapshot Project, DateTimeOffset At) : IDomainEvent;

/// <summary>The project got its Section: at creation (<see cref="PreviousSectionId"/> null) or when a moderator changed it.</summary>
public sealed record ProjectWasAssigned(ProjectSnapshot Project, Guid? PreviousSectionId) : IDomainEvent;

/// <summary>
/// The project is ready for its workflow: approved with a draft post (the first time, when the draft is attached), or
/// approved again after NeedsModeration (<see cref="Again"/>).
/// </summary>
public sealed record ProjectWasReady(ProjectSnapshot Project, bool Again) : IDomainEvent;
