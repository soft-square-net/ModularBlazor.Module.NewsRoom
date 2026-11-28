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
    /// The gateway's base address, for the calls to DynamicFields (the proposal form and the post kinds), Organization (the
    /// units) and Content (the draft posts). The calls carry the caller's access token and tenant. Empty: they are all
    /// unavailable, so creating, submitting and approving answer 503.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "";
}
