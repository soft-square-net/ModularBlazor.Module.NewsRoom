using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;

/// <summary>
/// <see cref="IWorkloadStore"/> on the scope's DbContext. An inbox handler must not save, so a record made here is looked
/// for among the tracked ones before the database is asked. Two deliveries that make the same record at once collide on its
/// unique index; the inbox then delivers one again.
/// </summary>
public sealed class WorkloadStore(NewsRoomDbContext db) : IWorkloadStore
{
    public async Task<WorkItemRecord> ItemAsync(string module, string type, string itemId, CancellationToken ct) =>
        db.WorkItems.Local.FirstOrDefault(i => i.Module == module && i.Type == type && i.ItemId == itemId)
        ?? await db.WorkItems.FirstOrDefaultAsync(i => i.Module == module && i.Type == type && i.ItemId == itemId, ct)
        ?? db.WorkItems.Add(new WorkItemRecord(module, type, itemId)).Entity;

    public async Task<ShiftRecord> ShiftAsync(int shiftId, CancellationToken ct) =>
        db.Shifts.Local.FirstOrDefault(s => s.ShiftId == shiftId)
        ?? await db.Shifts.FirstOrDefaultAsync(s => s.ShiftId == shiftId, ct)
        ?? db.Shifts.Add(new ShiftRecord(shiftId)).Entity;

    public async Task<ShiftAttendance?> AttendanceAsync(int shiftId, string userId, bool create, CancellationToken ct) =>
        db.Attendance.Local.FirstOrDefault(a => a.ShiftId == shiftId && a.UserId == userId)
        ?? await db.Attendance.FirstOrDefaultAsync(a => a.ShiftId == shiftId && a.UserId == userId, ct)
        ?? (create ? db.Attendance.Add(new ShiftAttendance(shiftId, userId)).Entity : null);

    public async Task<IReadOnlyList<ShiftAttendance>> AttendanceOfShiftAsync(int shiftId, CancellationToken ct)
    {
        await db.Attendance.Where(a => a.ShiftId == shiftId).LoadAsync(ct);
        return [.. db.Attendance.Local.Where(a => a.ShiftId == shiftId)];
    }

    public async Task<IReadOnlyList<ShiftRecord>> OpenShiftsOfSectionAsync(int sectionId, CancellationToken ct) =>
        await db.Shifts.Where(s => s.SectionId == sectionId && !s.Closed).ToListAsync(ct);

    public async Task<IReadOnlyList<ShiftRecord>> OpenShiftsInTreeAsync(string unitPath, CancellationToken ct)
    {
        var below = unitPath + "/";
        return await db.Shifts.Where(s => !s.Closed && s.UnitPath != null && (s.UnitPath == unitPath || s.UnitPath.StartsWith(below)))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ShiftRecord>> OpenShiftsBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        await db.Shifts.Where(s => !s.Closed && s.EndsAt > from && s.StartsAt < to).ToListAsync(ct);

    public async Task<IReadOnlyList<ShiftRecord>> RunningShiftsAsync(Guid unitId, DateTimeOffset endsAfter, CancellationToken ct)
    {
        Guid? unit = unitId;
        return await db.Shifts.AsNoTracking().Where(s => s.UnitId == unit && !s.Closed && s.EndsAt > endsAfter).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ShiftAttendance>> AttendanceOfShiftsAsync(IReadOnlyList<int> shiftIds, CancellationToken ct)
    {
        if (shiftIds.Count == 0) return [];
        var ids = shiftIds.ToList();
        return await db.Attendance.AsNoTracking().Where(a => ids.Contains(a.ShiftId)).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<string, int>> OpenItemCountsAsync(IReadOnlyList<string> userIds,
        ClosedWorkItemStates closed, CancellationToken ct)
    {
        var users = userIds.ToList();
        var keys = closed.StateKeys.ToList();
        var items = db.WorkItems
            .Where(i => i.AssigneeKind == WorkItemRecord.UserKind && users.Contains(i.AssigneeId!) && !i.Removed
                        && !keys.Contains(i.StateKey));
        // What each owner declares closed, per module and type (a state may be closed for one type and open for another).
        foreach (var declared in closed.Declared)
        {
            string module = declared.Module, type = declared.Type;
            var states = declared.States.ToList();
            items = items.Where(i => !(i.Module == module && i.Type == type && i.State != null && states.Contains(i.State)));
        }
        // Types that are never work (notices), whatever their state.
        foreach (var (module, type) in closed.NotWork())
            items = items.Where(i => !(i.Module == module && i.Type == type));

        var counted = await items
            .GroupBy(i => i.AssigneeId!)
            .Select(g => new { User = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        // A database may compare ids without case, so rows of one person can come back under one spelling.
        var asked = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var user in users)
            if (counted.FirstOrDefault(c => c.User == user) is { } found)
                asked[user] = found.Count;
        return asked;
    }

    public async Task<IReadOnlyList<string>> KnownUsersAsync(string module, CancellationToken ct)
    {
        var assigned = await db.WorkItems
            .Where(i => i.Module == module && i.AssigneeKind == WorkItemRecord.UserKind && !i.Removed)
            .Select(i => i.AssigneeId!).Distinct().ToListAsync(ct);
        var onShift = await db.Attendance
            .Where(a => db.Shifts.Any(s => s.ShiftId == a.ShiftId && !s.Closed))
            .Select(a => a.UserId).Distinct().ToListAsync(ct);
        return [.. assigned.Concat(onShift).Distinct(StringComparer.Ordinal)];
    }

    public async Task<IReadOnlyList<WorkItemRecord>> ItemsOfUserAsync(string module, string type, string userId, CancellationToken ct) =>
        await db.WorkItems
            .Where(i => i.Module == module && i.Type == type && i.AssigneeKind == WorkItemRecord.UserKind && i.AssigneeId == userId
                        && !i.Removed)
            .ToListAsync(ct);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
