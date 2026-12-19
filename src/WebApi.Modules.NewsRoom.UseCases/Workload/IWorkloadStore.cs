using soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

/// <summary>
/// The workload read model's storage (implemented in Infrastructure). The records it returns for changing are tracked, and
/// nothing is saved until <see cref="SaveAsync"/> or, for an event, the platform's inbox transaction does it. Asking twice
/// in one unit of work gives the same record, also before it is saved.
/// </summary>
public interface IWorkloadStore
{
    /// <summary>The work item, made new when unknown.</summary>
    Task<WorkItemRecord> ItemAsync(string module, string type, string itemId, CancellationToken ct);

    /// <summary>The shift, made new when unknown.</summary>
    Task<ShiftRecord> ShiftAsync(int shiftId, CancellationToken ct);

    /// <summary>A person's attendance of a shift; null when none is recorded and <paramref name="create"/> is false.</summary>
    Task<ShiftAttendance?> AttendanceAsync(int shiftId, string userId, bool create, CancellationToken ct);

    /// <summary>Everyone recorded for a shift.</summary>
    Task<IReadOnlyList<ShiftAttendance>> AttendanceOfShiftAsync(int shiftId, CancellationToken ct);

    /// <summary>The shifts of a legacy section that are not closed.</summary>
    Task<IReadOnlyList<ShiftRecord>> OpenShiftsOfSectionAsync(int sectionId, CancellationToken ct);

    /// <summary>The shifts whose stored unit path is at or below <paramref name="unitPath"/>, closed ones aside.</summary>
    Task<IReadOnlyList<ShiftRecord>> OpenShiftsInTreeAsync(string unitPath, CancellationToken ct);

    /// <summary>The shifts not closed that overlap the window.</summary>
    Task<IReadOnlyList<ShiftRecord>> OpenShiftsBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    /// <summary>The shifts of a unit (not those below it) that are not closed and end after <paramref name="endsAfter"/>.</summary>
    Task<IReadOnlyList<ShiftRecord>> RunningShiftsAsync(Guid unitId, DateTimeOffset endsAfter, CancellationToken ct);

    /// <summary>Everyone recorded for these shifts, read only.</summary>
    Task<IReadOnlyList<ShiftAttendance>> AttendanceOfShiftsAsync(IReadOnlyList<int> shiftIds, CancellationToken ct);

    /// <summary>
    /// How many open items each of these people has; those with none are left out. An item is open when it is assigned to
    /// the person, not removed, and its state is in neither of <paramref name="closed"/>'s lists.
    /// </summary>
    Task<IReadOnlyDictionary<string, int>> OpenItemCountsAsync(IReadOnlyList<string> userIds, ClosedWorkItemStates closed,
        CancellationToken ct);

    /// <summary>Everyone with an item of <paramref name="module"/> assigned, or recorded on a shift.</summary>
    Task<IReadOnlyList<string>> KnownUsersAsync(string module, CancellationToken ct);

    /// <summary>The items of a module and type now assigned to a person, removed ones aside.</summary>
    Task<IReadOnlyList<WorkItemRecord>> ItemsOfUserAsync(string module, string type, string userId, CancellationToken ct);

    Task SaveAsync(CancellationToken ct);
}
