using soft.square.net.Content.Contracts;
using soft.square.net.Shifts.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;

/// <summary>
/// Shifts' events into the workload read model. Member-added and member-removed are not needed: Shifts publishes
/// <c>shifts.updated.v1</c> with the whole rota after them. Runs in the platform's inbox transaction, so it never saves.
/// </summary>
public sealed class ShiftEventsHandler(WorkloadProjector projector) : IIntegrationEventHandler
{
    public static IReadOnlyList<string> Patterns { get; } =
    [
        ShiftsEvents.Published, ShiftsEvents.Updated, ShiftsEvents.Cancelled, ShiftsEvents.CheckedIn, ShiftsEvents.CheckedOut,
        ShiftsEvents.Ended, ShiftsEvents.SectionMoved
    ];

    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var at = envelope.OccurredAt;
        return envelope.Type switch
        {
            ShiftsEvents.Published => projector.ShiftAsync(envelope.DataAs<ShiftPublished>().Shift, false, at, ct),
            ShiftsEvents.Updated => projector.ShiftAsync(envelope.DataAs<ShiftUpdated>().Shift, false, at, ct),
            ShiftsEvents.Cancelled => projector.ShiftAsync(envelope.DataAs<ShiftCancelled>().Shift, true, at, ct),
            ShiftsEvents.Ended => projector.ShiftAsync(envelope.DataAs<ShiftEnded>().Shift, true, at, ct),
            ShiftsEvents.CheckedIn => projector.CheckedInAsync(envelope.DataAs<ShiftCheckedIn>(), ct),
            ShiftsEvents.CheckedOut => projector.CheckedOutAsync(envelope.DataAs<ShiftCheckedOut>(), ct),
            ShiftsEvents.SectionMoved => projector.SectionMovedAsync(envelope.DataAs<SectionMoved>(), envelope.UnitPath, ct),
            _ => Task.CompletedTask
        };
    }
}

/// <summary><c>{module}.work-item-assigned.v1</c> of every module, NewsRoom's own included.</summary>
public sealed class WorkItemAssignedHandler(WorkloadProjector projector) : IIntegrationEventHandler
{
    public const string Pattern = WorkItemEvents.AnyAssigned;

    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct) =>
        projector.ItemAsync(envelope.DataAs<WorkItemAssigned>().Item, envelope.OccurredAt, ct);
}

/// <summary><c>{module}.work-item-state-changed.v1</c> of every module.</summary>
public sealed class WorkItemStateHandler(WorkloadProjector projector) : IIntegrationEventHandler
{
    public const string Pattern = WorkItemEvents.AnyStateChanged;

    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct) =>
        projector.ItemAsync(envelope.DataAs<WorkItemStateChanged>().Item, envelope.OccurredAt, ct);
}

/// <summary>
/// <c>{module}.work-item-removed.v1</c> of every module: the item is nobody's work any more (deleted, archived, or taken
/// off its assignee). A later assignment brings it back, as long as it happened after the removal.
/// </summary>
public sealed class WorkItemRemovedHandler(WorkloadProjector projector) : IIntegrationEventHandler
{
    public const string Pattern = WorkItemEvents.AnyRemoved;

    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct) =>
        envelope.DataAs<WorkItemRemoved>().Ref is { } item
            ? projector.RemovedAsync(item.Module, item.Type, item.Id, envelope.OccurredAt, ct)
            : Task.CompletedTask;
}

/// <summary>A deleted or archived content is nobody's work (also for a Content that publishes no work-item-removed event).</summary>
public sealed class ContentRemovedHandler(WorkloadProjector projector) : IIntegrationEventHandler
{
    public static IReadOnlyList<string> Patterns { get; } = [ContentEventTypes.ContentDeleted, ContentEventTypes.ContentArchived];

    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct) =>
        envelope.DataAs<ContentFeedEvent>().ContentId is { } id
            ? projector.RemovedAsync(ContentWorkItems.Module, ContentWorkItems.Content, id.ToString("D"), envelope.OccurredAt, ct)
            : Task.CompletedTask;
}
