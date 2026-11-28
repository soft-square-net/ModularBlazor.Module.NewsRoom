namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases;

/// <summary>Module settings (section <c>NewsRoom</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class NewsRoomOptions
{
    /// <summary>The largest page a list returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>
    /// The gateway's base address, for the calls to DynamicFields (the proposal form) and Organization (the units). The
    /// calls carry the caller's access token and tenant. Empty: both are unavailable, so creating and submitting answer 503.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "";
}
