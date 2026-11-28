using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;

/// <summary><c>newsroom.proposal-submitted.v1</c>: added to the outbox by the save that submits the proposal.</summary>
public sealed class SubmittedToOutbox(IIntegrationEvents events) : IDomainEventHandler<ProposalWasSubmitted>
{
    public Task HandleAsync(ProposalWasSubmitted e, CancellationToken cancellationToken)
    {
        events.Publish(NewsRoomEventTypes.ProposalSubmitted,
            new ProposalSubmitted(e.ProposalId, e.Version, e.Title, e.AuthorId, e.UnitId, e.UnitPath, e.SuggestedCategories,
                e.FormVersion, e.Resubmitted, e.At),
            NewsRoomEventTypes.ProposalSubject(e.ProposalId), e.UnitPath);
        return Task.CompletedTask;
    }
}

/// <summary><c>newsroom.proposal-decided.v1</c>: added to the outbox by the save that makes the decision.</summary>
public sealed class DecidedToOutbox(IIntegrationEvents events) : IDomainEventHandler<ProposalWasDecided>
{
    public Task HandleAsync(ProposalWasDecided e, CancellationToken cancellationToken)
    {
        events.Publish(NewsRoomEventTypes.ProposalDecided,
            new ProposalDecided(e.ProposalId, e.Version, DecisionOf(e.Decision), e.Title, e.AuthorId, e.UnitId, e.UnitPath,
                e.SuggestedCategories, e.DecidedBy, e.Note, e.At),
            NewsRoomEventTypes.ProposalSubject(e.ProposalId), e.UnitPath);
        return Task.CompletedTask;
    }

    public static string DecisionOf(ProposalState decision) => decision switch
    {
        ProposalState.Approved => ProposalDecisions.Approved,
        ProposalState.Cancelled => ProposalDecisions.Cancelled,
        ProposalState.Returned => ProposalDecisions.Returned,
        _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "Not a decision.")
    };
}
