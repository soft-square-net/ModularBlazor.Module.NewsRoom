using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.Module.NewsRoom.Model;

namespace soft.square.net.Module.NewsRoom.Services;

/// <summary>A list from another module, or why it could not be read (the status; 0 when there was no answer).</summary>
public sealed record Read<T>(T? Value, int? Failed)
{
    public bool Ok => Failed is null;
}

/// <summary>
/// The reads the pages make from Organization, Content and DynamicFields, as the signed-in user, for names and pickers.
/// Each may fail on its own (the module is not installed, or the user lacks its permission): the page then shows ids.
/// </summary>
public sealed class NewsRoomDirectory(HttpClient http)
{
    public const string UnitsUrl = "api/organization/local/units";
    public const string CategoriesUrl = "api/content/categories";
    public const string PressesUrl = "api/content/presses";
    public const string KindsUrl = "api/dynamicfields/catalog/root-post-fields";
    public const string FormUrl = "api/dynamicfields/fields/" + FormDefinition.FormKey + "/versions/0";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record VersionWire(FormDefinition? Field);

    public Task<Read<List<UnitEntry>>> UnitsAsync(CancellationToken ct = default) => GetAsync<List<UnitEntry>>(UnitsUrl, ct);

    public Task<Read<List<CategoryEntry>>> CategoriesAsync(CancellationToken ct = default) =>
        GetAsync<List<CategoryEntry>>(CategoriesUrl, ct);

    public Task<Read<List<PressEntry>>> PressesAsync(CancellationToken ct = default) => GetAsync<List<PressEntry>>(PressesUrl, ct);

    public Task<Read<List<KindEntry>>> KindsAsync(CancellationToken ct = default) => GetAsync<List<KindEntry>>(KindsUrl, ct);

    /// <summary>Who is a member of a unit (needs org.read on it).</summary>
    public Task<Read<List<MemberEntry>>> MembersAsync(Guid unitId, CancellationToken ct = default) =>
        GetAsync<List<MemberEntry>>($"{UnitsUrl}/{unitId}/members", ct);

    /// <summary>The newest published proposal.default: 404 when the tenant has not published it.</summary>
    public async Task<Read<FormDefinition>> FormAsync(CancellationToken ct = default)
    {
        var read = await GetAsync<VersionWire>(FormUrl, ct);
        return read.Value?.Field is { Version: > 0, Properties: not null } field
            ? new Read<FormDefinition>(field, null)
            : new Read<FormDefinition>(null, read.Failed ?? 0);
    }

    private async Task<Read<T>> GetAsync<T>(string url, CancellationToken ct) where T : class
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return new Read<T>(null, (int)response.StatusCode);
            var value = await response.Content.ReadFromJsonAsync<T>(Json, ct);
            return value is null ? new Read<T>(null, 0) : new Read<T>(value, null);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException)
        {
            return new Read<T>(null, e is HttpRequestException { StatusCode: HttpStatusCode status } ? (int)status : 0);
        }
    }
}
