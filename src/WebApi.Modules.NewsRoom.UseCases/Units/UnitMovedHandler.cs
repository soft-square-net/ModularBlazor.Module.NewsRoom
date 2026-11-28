using Microsoft.Extensions.Logging;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

/// <summary>
/// <c>org.unit-moved.v1</c>: the stored unit paths of the proposals and projects at or below the unit follow the tree, so
/// moderation stays with whoever holds it on the new ancestors. Runs in the platform's inbox transaction, so it never saves.
/// </summary>
public sealed class UnitMovedHandler(IReadRepository<Proposal> proposals, IReadRepository<PostProject> projects,
    ILogger<UnitMovedHandler> log) : IIntegrationEventHandler
{
    public const string Pattern = OrgEvents.UnitMoved;

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var moved = envelope.DataAs<UnitMoved>();
        if (string.IsNullOrEmpty(moved.OldPath) || string.IsNullOrEmpty(moved.NewPath) || moved.OldPath == moved.NewPath) return;

        // The specification tracks what it returns, so the platform saves the new paths with the inbox row.
        var count = 0;
        foreach (var proposal in await proposals.ListAsync(new ProposalsInUnitTreeSpec(moved.OldPath), ct))
            if (proposal.RebaseUnit(moved.OldPath, moved.NewPath)) count++;
        var rebased = 0;
        foreach (var project in await projects.ListAsync(new ProjectsInUnitTreeSpec(moved.OldPath), ct))
            if (project.RebaseUnit(moved.OldPath, moved.NewPath)) rebased++;
        if (count > 0 || rebased > 0)
            log.LogInformation("Unit {Unit} moved: {Proposals} proposals and {Projects} projects rebased", moved.UnitId, count, rebased);
    }
}
