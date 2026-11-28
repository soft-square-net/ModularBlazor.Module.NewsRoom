using soft.square.net.Shifts.Contracts;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

/// <summary>
/// Builds the read model from what Shifts and the work-item owners say. Their events carry no versions and may come late,
/// twice or in any order, so every change is applied with the time it happened: the newest snapshot of a shift wins,
/// a person's latest check-in and latest check-out are both kept, and a work item keeps its newest picture. Applying
/// anything again changes nothing. It never saves.
/// </summary>
public sealed class WorkloadProjector(IWorkloadStore store)
{
    /// <summary>A whole shift as it was at <paramref name="at"/>; <paramref name="closed"/> for a cancelled one.</summary>
    public async Task ShiftAsync(ShiftSnapshot snapshot, bool closed, DateTimeOffset at, CancellationToken ct)
    {
        var shift = await store.ShiftAsync(snapshot.ShiftId, ct);
        var newest = shift.Apply(snapshot.SectionId, snapshot.UnitId, snapshot.UnitPath, snapshot.StartsAt, snapshot.EndsAt,
            closed || snapshot.EndedAt is not null, at);

        var recorded = (await store.AttendanceOfShiftAsync(snapshot.ShiftId, ct)).ToDictionary(a => a.UserId, StringComparer.Ordinal);
        var checkedIn = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in (snapshot.Members ?? []).Where(m => Fits(m.UserId)).GroupBy(m => m.UserId, StringComparer.Ordinal))
        {
            var start = member.Max(m => m.CheckedInAt);
            var end = member.Max(m => m.CheckedOutAt);
            if (!recorded.TryGetValue(member.Key, out var row))
            {
                if (start is null) continue;
                row = (await store.AttendanceAsync(snapshot.ShiftId, member.Key, create: true, ct))!;
            }
            if (start is { } checkIn)
            {
                row.CheckedIn(checkIn);
                checkedIn.Add(member.Key);
            }
            if (end is { } checkOut) row.CheckedOut(checkOut);
            row.SetRoles(member.Select(m => m.RoleKey), at);
        }

        // The newest picture says who is in: someone checked in before it whom it no longer shows has left the rota.
        if (!newest) return;
        foreach (var row in recorded.Values)
            if (row.Present && row.CheckedInAt < at && !checkedIn.Contains(row.UserId))
                row.CheckedOut(at);
    }

    public async Task CheckedInAsync(ShiftCheckedIn data, CancellationToken ct)
    {
        if (!Fits(data.UserId)) return;
        var shift = await store.ShiftAsync(data.ShiftId, ct);
        shift.StandIn(data.UnitId, data.At);
        var row = await store.AttendanceAsync(data.ShiftId, data.UserId, create: false, ct);
        if (row is null)
        {
            // A newer snapshot would have made the row: without one, that person was not on the rota any more.
            if (data.At < shift.SnapshotAt) return;
            row = (await store.AttendanceAsync(data.ShiftId, data.UserId, create: true, ct))!;
        }
        row.CheckedIn(data.At);
        row.SetRoles(data.RoleKeys ?? [], data.At);
    }

    public async Task CheckedOutAsync(ShiftCheckedOut data, CancellationToken ct)
    {
        if (!Fits(data.UserId)) return;
        // Recorded even before the check-in is seen, so a late check-in does not bring them back.
        (await store.AttendanceAsync(data.ShiftId, data.UserId, create: true, ct))!.CheckedOut(data.At);
    }

    public async Task SectionMovedAsync(SectionMoved data, string? unitPath, CancellationToken ct)
    {
        foreach (var shift in await store.OpenShiftsOfSectionAsync(data.SectionId, ct))
            shift.MoveToUnit(data.UnitId, unitPath);
    }

    /// <summary>A work item as it was at <paramref name="at"/>.</summary>
    public async Task ItemAsync(WorkItemSnapshot item, DateTimeOffset at, CancellationToken ct)
    {
        if (item.Ref is not { } reference || !Fits(reference.Module, reference.Type, reference.Id)) return;
        var record = await store.ItemAsync(reference.Module, reference.Type, reference.Id, ct);
        record.Apply(item.State, item.Assignee?.Kind.ToString(), item.Assignee?.Id, at);
    }

    /// <summary>The owner deleted or archived the item.</summary>
    public async Task RemovedAsync(string module, string type, string itemId, DateTimeOffset at, CancellationToken ct)
    {
        if (!Fits(module, type, itemId)) return;
        (await store.ItemAsync(module, type, itemId, ct)).Remove(at);
    }

    private static bool Fits(string? userId) => userId is { Length: > 0 and <= ShiftAttendance.UserIdMaxLength };

    private static bool Fits(string? module, string? type, string? id) =>
        module is { Length: > 0 and <= WorkItemRecord.ModuleMaxLength } && type is { Length: > 0 and <= WorkItemRecord.TypeMaxLength }
        && id is { Length: > 0 and <= WorkItemRecord.ItemIdMaxLength };
}
