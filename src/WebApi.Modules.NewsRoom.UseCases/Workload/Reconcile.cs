using Microsoft.Extensions.Logging;
using soft.square.net.Content.Contracts;
using soft.square.net.Shifts.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

/// <summary>Shifts' API, as the caller.</summary>
public interface IShiftsSource
{
    /// <summary>The shifts that overlap the window, as far as the caller may see them.</summary>
    Task<IReadOnlyList<ShiftSnapshot>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}

/// <summary>One content assigned to someone, as Content lists it.</summary>
public sealed record AssignedContent(Guid Id, string Stage);

/// <summary>The contents assigned to a person. <see cref="Complete"/> is false when Content's page was full.</summary>
public sealed record AssignedContents(IReadOnlyList<AssignedContent> Items, bool Complete);

/// <summary>Content's API, as the caller.</summary>
public interface IContentAssignments
{
    Task<AssignedContents> OfUserAsync(string userId, CancellationToken ct);
}

/// <summary>A module reconciliation reads from could not be reached, or refused the call (503).</summary>
public sealed class SourceUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Reads Shifts and Content again and brings the read model up to date: after installing NewsRoom into a running
/// deployment, or when events were lost. Without <paramref name="Prune"/> it only adds and corrects. With it, it also
/// closes shifts Shifts no longer lists and removes assignments Content no longer lists, which is only right when the
/// caller can see every shift and every content: what they may not see looks the same as what is gone.
/// </summary>
public sealed record ReconcileWorkloadCommand(bool Prune = false) : ICommand<Result<ReconcileReport>>;

/// <summary><see cref="UsersTruncated"/>: people with more contents than one page, whose assignments were not pruned.</summary>
public sealed record ReconcileReport(int ShiftsRead, int ShiftsClosed, int UsersRead, int ContentsRead, int ContentsRemoved,
    int UsersTruncated);

public sealed class ReconcileWorkloadHandler(IWorkloadStore store, WorkloadProjector projector, IShiftsSource shifts,
    IContentAssignments contents, ProposalAccess access, TimeProvider clock, ILogger<ReconcileWorkloadHandler> log)
    : ICommandHandler<ReconcileWorkloadCommand, Result<ReconcileReport>>
{
    /// <summary>Far enough back for a shift still in its check-out grace, far enough ahead for early check-ins.</summary>
    public static readonly TimeSpan Back = TimeSpan.FromDays(2);
    public static readonly TimeSpan Ahead = TimeSpan.FromDays(1);

    public async ValueTask<Result<ReconcileReport>> Handle(ReconcileWorkloadCommand command, CancellationToken ct)
    {
        var allowed = await access.RequireTenantManagerAsync(ct);
        if (!allowed.IsSuccess) return allowed.As<ReconcileReport>();

        var readAt = clock.GetUtcNow();
        IReadOnlyList<ShiftSnapshot> running;
        var assigned = new Dictionary<string, AssignedContents>(StringComparer.Ordinal);
        try
        {
            running = await shifts.ListAsync(readAt - Back, readAt + Ahead, ct);
            var users = (await store.KnownUsersAsync(ContentWorkItems.Module, ct))
                .Concat(running.SelectMany(s => s.Members).Select(m => m.UserId))
                .Distinct(StringComparer.Ordinal).ToList();
            foreach (var user in users) assigned[user] = await contents.OfUserAsync(user, ct);
        }
        catch (SourceUnavailableException e)
        {
            log.LogWarning(e, "The workload was not reconciled: {Reason}", e.Message);
            return Result<ReconcileReport>.Unavailable($"The workload was not reconciled ({e.Message}); nothing was changed.");
        }

        // What to remove is decided before anything is applied: a content that moved to another person is in their list.
        var listed = assigned.Values.SelectMany(a => a.Items).Select(c => c.Id.ToString("D")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var closed = 0;
        var removed = 0;
        if (command.Prune)
        {
            var ids = running.Select(s => s.ShiftId).ToHashSet();
            foreach (var shift in await store.OpenShiftsBetweenAsync(readAt - Back, readAt + Ahead, ct))
                if (!ids.Contains(shift.ShiftId) && shift.SnapshotAt < readAt)
                {
                    shift.Close();
                    closed++;
                }
            foreach (var (user, found) in assigned.Where(a => a.Value.Complete))
                foreach (var item in await store.ItemsOfUserAsync(ContentWorkItems.Module, ContentWorkItems.Content, user, ct))
                    if (!listed.Contains(item.ItemId) && item.Remove(readAt))
                        removed++;
        }

        foreach (var shift in running) await projector.ShiftAsync(shift, false, readAt, ct);
        var read = 0;
        foreach (var (user, found) in assigned)
            foreach (var content in found.Items)
            {
                var record = await store.ItemAsync(ContentWorkItems.Module, ContentWorkItems.Content, content.Id.ToString("D"), ct);
                record.Apply(content.Stage, WorkItemRecord.UserKind, user, readAt);
                read++;
            }

        await store.SaveAsync(ct);
        return new ReconcileReport(running.Count, closed, assigned.Count, read, removed, assigned.Values.Count(a => !a.Complete));
    }
}
