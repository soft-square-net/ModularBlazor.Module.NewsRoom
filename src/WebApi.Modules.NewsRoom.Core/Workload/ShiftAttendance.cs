namespace soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;

/// <summary>
/// One person's attendance of one shift: the latest check-in and the latest check-out seen. Keeping the latest of each
/// gives the same answer in whatever order, and however often, the events arrive.
/// </summary>
public sealed class ShiftAttendance : ITenantOwned
{
    public const int UserIdMaxLength = 200;
    public const int RoleKeyListMaxLength = 500;

    private ShiftAttendance() { } // EF Core

    public ShiftAttendance(int shiftId, string userId)
    {
        ShiftId = shiftId;
        UserId = userId;
        RolesAt = DateTimeOffset.UnixEpoch;
    }

    public int Id { get; private set; }
    public string TenantId { get; set; } = "";

    public int ShiftId { get; private set; }
    public string UserId { get; private set; } = "";

    /// <summary>The roles on the shift's rota, comma separated (null: unknown).</summary>
    public string? RoleKeyList { get; private set; }

    public IReadOnlyList<string> RoleKeys => RoleKeyList is null ? [] : RoleKeyList.Split(',');

    public DateTimeOffset RolesAt { get; private set; }

    public DateTimeOffset? CheckedInAt { get; private set; }
    public DateTimeOffset? CheckedOutAt { get; private set; }

    public int Version { get; private set; }

    /// <summary>Checked in, and not checked out since.</summary>
    public bool Present => CheckedInAt is { } start && (CheckedOutAt is not { } end || end < start);

    public void CheckedIn(DateTimeOffset at)
    {
        if (CheckedInAt >= at) return;
        CheckedInAt = at;
        Version++;
    }

    public void CheckedOut(DateTimeOffset at)
    {
        if (CheckedOutAt >= at) return;
        CheckedOutAt = at;
        Version++;
    }

    /// <summary>The roles as of <paramref name="at"/>; older ones are ignored.</summary>
    public void SetRoles(IEnumerable<string> roles, DateTimeOffset at)
    {
        if (at < RolesAt) return;
        var list = "";
        foreach (var role in roles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var next = list.Length == 0 ? role : $"{list},{role}";
            if (next.Length > RoleKeyListMaxLength) break;
            list = next;
        }
        RolesAt = at;
        var value = list.Length == 0 ? null : list;
        if (value == RoleKeyList) return;
        RoleKeyList = value;
        Version++;
    }
}
