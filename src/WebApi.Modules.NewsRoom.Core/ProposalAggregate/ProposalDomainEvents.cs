namespace soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

/// <summary>
/// Raised by <see cref="Proposal.Submit"/> and handled in the same save (the outbox). It carries what the proposal was at
/// that moment, so a later change in the same unit of work does not alter what is published.
/// </summary>
public sealed record ProposalWasSubmitted(int ProposalId, int Version, string Title, string AuthorId, Guid UnitId, string UnitPath,
    IReadOnlyList<string> SuggestedCategories, int FormVersion, bool Resubmitted, DateTimeOffset At) : IDomainEvent;

/// <summary>Raised when a moderator approves, cancels or returns a submitted proposal; handled in the same save.</summary>
public sealed record ProposalWasDecided(int ProposalId, int Version, ProposalState Decision, string Title, string AuthorId, Guid UnitId,
    string UnitPath, IReadOnlyList<string> SuggestedCategories, string DecidedBy, string? Note, DateTimeOffset At) : IDomainEvent;
