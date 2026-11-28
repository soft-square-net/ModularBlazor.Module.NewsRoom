using Microsoft.Extensions.Logging;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

/// <summary>
/// <c>org.unit-moved.v1</c>: the stored unit paths of the proposals, projects, bindings and shifts at or below the unit
/// follow the tree, so moderation stays with whoever holds it on the new ancestors. A project that gains a workflow
/// binding by the move is announced. Runs in the platform's inbox transaction, so it never saves.
/// </summary>
public sealed class UnitMovedHandler(IReadRepository<Proposal> proposals, IReadRepository<PostProject> projects,
    IReadRepository<WorkflowBinding> bindings, IWorkloadStore workload, BindingAnnouncer announcer,
    ILogger<UnitMovedHandler> log) : IIntegrationEventHandler
{
    public const string Pattern = OrgEvents.UnitMoved;

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var moved = envelope.DataAs<UnitMoved>();
        if (string.IsNullOrEmpty(moved.OldPath) || string.IsNullOrEmpty(moved.NewPath) || moved.OldPath == moved.NewPath) return;

        // The projects whose Section moves. A binding is found by the unit ids on a path, so the same bindings, asked
        // about the old and the new path, tell which of them gain one. Asked before the tracked projects are changed.
        var postBindings = await bindings.ListAsync(new BindingsOfTypeSpec(BindingKind.Post), ct);
        var waiting = (await projects.ListAsync(new ProjectsAwaitingWorkflowSpec(), ct))
            .Select(p => (Project: p, PathBefore: p.SectionPath, PathAfter: UnitTree.Rebased(p.SectionPath, moved.OldPath, moved.NewPath)))
            .Where(p => p.PathBefore != p.PathAfter)
            .ToList();
        var announced = announcer.Announce(waiting, postBindings, postBindings);

        // The specifications track what they return, so the platform saves the new paths with the inbox row.
        foreach (var binding in await bindings.ListAsync(new AllBindingsSpec(), ct))
            binding.RebaseUnit(moved.OldPath, moved.NewPath);
        foreach (var shift in await workload.OpenShiftsInTreeAsync(moved.OldPath, ct))
            shift.RebaseUnit(moved.OldPath, moved.NewPath);

        var count = 0;
        foreach (var proposal in await proposals.ListAsync(new ProposalsInUnitTreeSpec(moved.OldPath), ct))
            if (proposal.RebaseUnit(moved.OldPath, moved.NewPath)) count++;
        var rebased = 0;
        foreach (var project in await projects.ListAsync(new ProjectsInUnitTreeSpec(moved.OldPath), ct))
            if (project.RebaseUnit(moved.OldPath, moved.NewPath)) rebased++;
        if (count > 0 || rebased > 0 || announced > 0)
            log.LogInformation(
                "Unit {Unit} moved: {Proposals} proposals and {Projects} projects rebased, {Announced} projects gained a binding",
                moved.UnitId, count, rebased, announced);
    }
}
