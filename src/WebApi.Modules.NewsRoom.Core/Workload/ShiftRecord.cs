namespace soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;

/// <summary>
/// NewsRoom's copy of one Shifts shift: its unit and times, from the newest snapshot seen (<see cref="SnapshotAt"/>).
/// A check-in that arrives before any snapshot makes a stand-in record, which the first snapshot replaces.
/// <see cref="Closed"/> (ended or cancelled) is for good: nothing late can reopen a shift.
/// </summary>
public sealed class ShiftRecord : ITenantOwned
{
    public const int UnitPathMaxLength = ProposalAggregate.Proposal.UnitPathMaxLength;

    /// <summary>How long a shift known only from a check-in is taken to last.</summary>
    public static readonly TimeSpan StandInLength = TimeSpan.FromHours(12);

    private ShiftRecord() { } // EF Core

    public ShiftRecord(int shiftId)
    {
        ShiftId = shiftId;
        SnapshotAt = DateTimeOffset.UnixEpoch;
    }

    public int Id { get; private set; }
    public string TenantId { get; set; } = "";

    /// <summary>Shifts' id.</summary>
    public int ShiftId { get; private set; }

    /// <summary>The legacy Shifts section, for when it moves to Organization.</summary>
    public int? SectionId { get; private set; }

    public Guid? UnitId { get; private set; }
    public string? UnitPath { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }

    public bool Closed { get; private set; }

    /// <summary>When the newest applied snapshot was taken; <see cref="DateTimeOffset.UnixEpoch"/> (older than any event) for a stand-in.</summary>
    public DateTimeOffset SnapshotAt { get; private set; }

    public int Version { get; private set; }

    /// <summary>Applies a snapshot. False: a newer one is already stored (a late close still closes).</summary>
    public bool Apply(int? sectionId, Guid? unitId, string? unitPath, DateTimeOffset startsAt, DateTimeOffset endsAt, bool closed,
        DateTimeOffset at)
    {
        if (at < SnapshotAt)
        {
            if (closed) Close();
            return false;
        }
        var path = unitPath is { Length: > 0 and <= UnitPathMaxLength } ? unitPath : null;
        // A source without paths (Shifts' API, at reconciliation) keeps the one known for the same unit.
        UnitPath = path ?? (unitId == UnitId ? UnitPath : null);
        UnitId = unitId;
        SectionId = sectionId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Closed |= closed;
        SnapshotAt = at;
        Version++;
        return true;
    }

    /// <summary>What a check-in tells about a shift no snapshot has described yet.</summary>
    public void StandIn(Guid? unitId, DateTimeOffset checkedInAt)
    {
        if (SnapshotAt != DateTimeOffset.UnixEpoch || unitId is null) return;
        UnitId = unitId;
        StartsAt = checkedInAt;
        EndsAt = checkedInAt + StandInLength;
        Version++;
    }

    /// <summary>The shift's section became an Organization unit (<c>shifts.section-moved.v1</c>).</summary>
    public void MoveToUnit(Guid unitId, string? unitPath)
    {
        var path = unitPath is { Length: > 0 and <= UnitPathMaxLength } ? unitPath : null;
        if (UnitId == unitId && (path is null || path == UnitPath)) return;
        UnitId = unitId;
        UnitPath = path;
        Version++;
    }

    public void Close()
    {
        if (Closed) return;
        Closed = true;
        Version++;
    }

    public bool RebaseUnit(string oldPath, string newPath)
    {
        if (UnitPath is null) return false;
        var rebased = UnitTree.Rebased(UnitPath, oldPath, newPath);
        if (rebased == UnitPath) return false;
        UnitPath = rebased;
        Version++;
        return true;
    }
}
