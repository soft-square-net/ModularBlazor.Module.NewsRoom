using soft.square.net.NewsRoom.Contracts;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;

/// <summary>A project as the platform's work-item contract sees it: <c>newsroom:project:{id}</c>, assigned to its Section.</summary>
public static class ProjectWorkItem
{
    /// <summary>
    /// What the manifest declares for "My work": the project's page, and the states in which it needs no more work. Only
    /// Published and Killed are closed: a Scheduled project can still be unscheduled back to the desk, or sent back to the
    /// moderator, and a Published one comes back to the desk when its post is taken down.
    /// <para>NewsRoom never deletes a project (a killed one stays, closed), so it publishes no work-item-removed. Whatever
    /// comes to delete one has to publish it in the same save.</para>
    /// </summary>
    public static WorkItemTypeDefinition Type { get; } = new(NewsRoomWorkItems.Project)
    {
        PagePattern = "newsroom/projects/{id}",
        ClosedStates = [ProjectStates.Published, ProjectStates.Killed]
    };

    public static WorkItemSnapshot Of(ProjectSnapshot p) =>
        new(new WorkItemRef(NewsRoomWorkItems.Module, NewsRoomWorkItems.Project, p.ProjectId.ToString("D")), p.Title,
            p.State.ToString(), WorkItemAssignee.Unit(UnitPaths.Id(p.SectionId)), null, UnitPaths.Id(p.SectionId))
        {
            // The project's version grows with every change, so a consumer need not trust the replicas' clocks.
            Sequence = p.Version
        };
}

/// <summary>
/// <c>newsroom.project-state-changed.v1</c> and, for a change (not the creation), <c>newsroom.work-item-state-changed.v1</c>:
/// added to the outbox by the save that makes the change.
/// </summary>
public sealed class ProjectStateToOutbox(IIntegrationEvents events) : IDomainEventHandler<ProjectStateWasChanged>
{
    public Task HandleAsync(ProjectStateWasChanged e, CancellationToken cancellationToken)
    {
        var p = e.Project;
        events.Publish(NewsRoomEventTypes.ProjectStateChanged,
            new ProjectStateChanged(p.ProjectId, p.ProposalId, p.Version, p.ApprovalNumber, e.Previous?.ToString(), p.State.ToString(),
                p.PostId, p.PostKind, p.SectionId, p.SectionPath, p.Title, e.By, e.Reason, e.At),
            NewsRoomEventTypes.ProjectSubject(p.ProjectId), p.SectionPath);
        if (e.Previous is { } previous)
            events.PublishWorkItemStateChanged(ProjectWorkItem.Of(p), previous.ToString(), p.SectionPath);
        return Task.CompletedTask;
    }
}

/// <summary><c>newsroom.work-item-assigned.v1</c>: the project's Section, at creation and when it changes.</summary>
public sealed class ProjectAssignedToOutbox(IIntegrationEvents events) : IDomainEventHandler<ProjectWasAssigned>
{
    public Task HandleAsync(ProjectWasAssigned e, CancellationToken cancellationToken)
    {
        events.PublishWorkItemAssigned(ProjectWorkItem.Of(e.Project),
            e.PreviousSectionId is { } previous ? WorkItemAssignee.Unit(UnitPaths.Id(previous)) : null, e.Project.SectionPath);
        return Task.CompletedTask;
    }
}

/// <summary><c>newsroom.project-approved.v1</c> and <c>newsroom.project-reapproved.v1</c>: what a workflow starts from.</summary>
public sealed class ProjectReadyToOutbox(IIntegrationEvents events) : IDomainEventHandler<ProjectWasReady>
{
    public Task HandleAsync(ProjectWasReady e, CancellationToken cancellationToken)
    {
        var p = e.Project;
        events.Publish(e.Again ? NewsRoomEventTypes.ProjectReapproved : NewsRoomEventTypes.ProjectApproved,
            ProjectEventData.Approved(p), NewsRoomEventTypes.ProjectSubject(p.ProjectId), p.SectionPath);
        return Task.CompletedTask;
    }
}

/// <summary>The data a workflow starts from, as the project events carry it.</summary>
public static class ProjectEventData
{
    /// <summary>For a project that has its draft post.</summary>
    public static ProjectApproved Approved(ProjectSnapshot p) =>
        new(p.ProjectId, p.ProposalId, p.Version, p.ApprovalNumber, p.PostId!.Value, p.PostPublicId!, p.PostKind, p.SectionId,
            p.SectionPath, p.Categories, p.Title, p.ProposalAuthorId, p.ProposalUnitId, p.ProposalUnitPath, p.ApprovedBy,
            p.ApprovedAt, p.ApprovalNote);
}

/// <summary><c>newsroom.project-details-changed.v1</c>.</summary>
public sealed class ProjectDetailsToOutbox(IIntegrationEvents events) : IDomainEventHandler<ProjectDetailsWereChanged>
{
    public Task HandleAsync(ProjectDetailsWereChanged e, CancellationToken cancellationToken)
    {
        var p = e.Project;
        events.Publish(NewsRoomEventTypes.ProjectDetailsChanged,
            new ProjectDetailsChanged(p.ProjectId, p.ProposalId, p.Version, p.ApprovalNumber, p.State.ToString(), p.PostId, p.PostKind,
                p.SectionId, p.SectionPath, p.Categories, p.Title, e.At),
            NewsRoomEventTypes.ProjectSubject(p.ProjectId), p.SectionPath);
        return Task.CompletedTask;
    }
}
