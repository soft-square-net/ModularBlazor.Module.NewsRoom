namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases;

/// <summary>Module settings (section <c>NewsRoom</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class NewsRoomOptions
{
    /// <summary>The largest page a list returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>The most posts one approval makes.</summary>
    public int MaxProjectsPerApproval { get; set; } = 10;

    /// <summary>The Organization unit type a project's unit must have; empty: any unit.</summary>
    public string SectionTypeKey { get; set; } = "section";

    /// <summary>
    /// How long a request for a draft post is considered under way: no other one starts for that project meanwhile. Keep
    /// it longer than the 30 seconds a call to Content may take.
    /// </summary>
    public int DraftLeaseSeconds { get; set; } = 90;

    /// <summary>
    /// Work-item states that are no longer anyone's open work, as <c>module:state</c>, comma separated, on top of the states
    /// each module declares closed in its manifest (read from the host's work-item type catalog). Add a tenant pipeline's own
    /// final stages here, and those of a module that declares none or runs only in another pool.
    /// </summary>
    public string ClosedWorkItemStates { get; set; } = DefaultClosedWorkItemStates;

    public const string DefaultClosedWorkItemStates = "content:accepted,newsroom:Published,newsroom:Killed";

    /// <summary>How long after its planned end a shift still counts as running when nothing said that it ended.</summary>
    public int StaleAttendanceHours { get; set; } = 12;

    public IReadOnlyList<string> ClosedStateKeys() =>
        (ClosedWorkItemStates ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Work-item types that never count as anyone's work, as <c>module:type</c>, comma separated: notices that My Work lists
    /// but that take no work (Impersonation's "someone acted as you" stays unread until its reader opens it). Empty: every
    /// type counts.
    /// </summary>
    public string NotWorkItemTypes { get; set; } = DefaultNotWorkItemTypes;

    public const string DefaultNotWorkItemTypes = "impersonation:notice";

    public IReadOnlyList<string> NotWorkTypeKeys() =>
        (NotWorkItemTypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// The gateway's base address, for the calls to DynamicFields (the proposal form and the post kinds), Organization (the
    /// units), Content (the draft posts and reconciliation) and Shifts (reconciliation). The calls carry the caller's access token and tenant. Empty: they are all
    /// unavailable, so creating, submitting and approving answer 503.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "";
}
