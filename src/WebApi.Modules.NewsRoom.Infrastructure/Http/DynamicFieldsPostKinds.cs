using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;

/// <summary>
/// <see cref="IPostKinds"/> over DynamicFields' API, through the gateway, as the caller (who needs
/// <c>dynamicfields.read</c>): <c>GET catalog/root-post-fields</c> and <c>GET fields/{key}/versions/{version}</c>.
/// Nothing is cached: it is asked only when a moderator decides and when a draft post is made.
/// </summary>
public sealed class DynamicFieldsPostKinds(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant,
    IOptions<NewsRoomOptions> options) : IPostKinds
{
    public const string KindsPath = "/api/dynamicfields/catalog/root-post-fields";

    public static string VersionPath(string key, int version) => $"/api/dynamicfields/fields/{Uri.EscapeDataString(key)}/versions/{version}";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record KindWire(string? Key, int Version);
    private sealed record VersionWire(FieldWire? Field);
    private sealed record FieldWire(string? Key, List<PropertyWire>? Properties);
    private sealed record PropertyWire(string? Key, string? Kind, bool Multiple);

    public async Task<IReadOnlyList<PostKindInfo>> ListAsync(CancellationToken ct)
    {
        var kinds = await GetAsync<List<KindWire>>(KindsPath, ct);
        return [.. kinds.Where(k => k.Key is { Length: > 0 } && k.Version > 0).Select(k => new PostKindInfo(k.Key!, k.Version))];
    }

    public async Task<IReadOnlyDictionary<string, string>> ValuesAsync(string key, int version, CancellationToken ct)
    {
        var found = await GetAsync<VersionWire>(VersionPath(key, version), ct);
        if (found.Field is not { Properties: { } properties } field || field.Key != key)
            throw new PostKindsUnavailableException($"DynamicFields did not send version {version} of {key}");
        // A list value is left out: the proposal has single values.
        return properties.Where(p => p.Key is { Length: > 0 } && p.Kind is not null && !p.Multiple)
            .ToDictionary(p => p.Key!, p => p.Kind!, StringComparer.Ordinal);
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken ct) where T : class
    {
        var baseUrl = CallerRequest.Gateway(options.Value.ApiBaseUrl)
                      ?? throw new PostKindsUnavailableException("NewsRoom:ApiBaseUrl is not set to an http(s) address");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + path);
            request.Headers.CopyCaller(accessor, tenant);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new PostKindsUnavailableException($"DynamicFields answered {(int)response.StatusCode} {response.ReasonPhrase}");
            return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                   ?? throw new PostKindsUnavailableException("DynamicFields sent an empty answer");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new PostKindsUnavailableException($"DynamicFields could not be reached: {e.Message}", e);
        }
    }
}
