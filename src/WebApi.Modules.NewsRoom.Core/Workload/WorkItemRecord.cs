namespace soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;

/// <summary>
/// NewsRoom's copy of one work item of any module, from the platform's work-item events. The events carry no version and
/// may come late or twice, so what happened last (<see cref="SourceAt"/>) wins. It is not an aggregate: it is a read
/// model, which can be rebuilt from the owners.
/// </summary>
public sealed class WorkItemRecord : ITenantOwned
{
    public const int ModuleMaxLength = 64;
    public const int TypeMaxLength = 64;
    public const int ItemIdMaxLength = 100;
    public const int StateMaxLength = 64;
    public const int StateKeyMaxLength = ModuleMaxLength + 1 + StateMaxLength;
    public const int AssigneeKindMaxLength = 16;
    public const int AssigneeIdMaxLength = 200;

    /// <summary>The assignee kind of a person.</summary>
    public const string UserKind = "user";

    private WorkItemRecord() { } // EF Core

    public WorkItemRecord(string module, string type, string itemId)
    {
        Module = module;
        Type = type;
        ItemId = itemId;
        SourceAt = DateTimeOffset.UnixEpoch;
        StateKey = Key(module, "");
    }

    public int Id { get; private set; }
    public string TenantId { get; set; } = "";

    public string Module { get; private set; } = "";
    public string Type { get; private set; } = "";
    public string ItemId { get; private set; } = "";

    public string? State { get; private set; }

    /// <summary><c>{module}:{state}</c>, which the settings' closed states are compared with.</summary>
    public string StateKey { get; private set; } = "";

    /// <summary><c>user</c>, <c>shift</c>, <c>role</c> or <c>unit</c>; null when nobody has it.</summary>
    public string? AssigneeKind { get; private set; }
    public string? AssigneeId { get; private set; }

    /// <summary>Deleted or archived by its owner: not anyone's work.</summary>
    public bool Removed { get; private set; }

    /// <summary>When what is stored happened.</summary>
    public DateTimeOffset SourceAt { get; private set; }

    public int Version { get; private set; }

    public static string Key(string module, string state) => $"{module}:{state}";

    /// <summary>The item as it was at <paramref name="at"/>. False: something newer is already stored.</summary>
    public bool Apply(string? state, string? assigneeKind, string? assigneeId, DateTimeOffset at)
    {
        if (at < SourceAt) return false;
        State = string.IsNullOrEmpty(state) ? null : state.Length <= StateMaxLength ? state : state[..StateMaxLength];
        StateKey = Key(Module, State ?? "");
        // An assignee that does not fit is one this model cannot count: better none than a wrong, shortened one.
        var assigned = assigneeKind is { Length: > 0 and <= AssigneeKindMaxLength }
                       && assigneeId is { Length: > 0 and <= AssigneeIdMaxLength };
        AssigneeKind = assigned ? assigneeKind!.ToLowerInvariant() : null;
        AssigneeId = assigned ? assigneeId : null;
        Removed = false;
        SourceAt = at;
        Version++;
        return true;
    }

    /// <summary>The owner deleted or archived it at <paramref name="at"/>.</summary>
    public bool Remove(DateTimeOffset at)
    {
        if (at < SourceAt) return false;
        Removed = true;
        SourceAt = at;
        Version++;
        return true;
    }
}
