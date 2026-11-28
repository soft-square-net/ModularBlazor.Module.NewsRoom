using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.Shifts.Contracts;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;

/// <summary>A GET of another module's JSON through the gateway, as the caller, for reconciliation.</summary>
internal static class SourceCall
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<T> GetAsync<T>(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant, string? baseUrl,
        string module, string route, CancellationToken ct) where T : class
    {
        var gateway = CallerRequest.Gateway(baseUrl)
                      ?? throw new SourceUnavailableException("NewsRoom:ApiBaseUrl is not set to an http(s) address");
        try
        {
            if (http.BaseAddress is null)
            {
                http.BaseAddress = new Uri(gateway + "/");
                http.DefaultRequestHeaders.CopyCaller(accessor, tenant);
            }
            using var response = await http.GetAsync(route, ct);
            if (!response.IsSuccessStatusCode)
                throw new SourceUnavailableException($"{module} answered {(int)response.StatusCode}");
            return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                   ?? throw new SourceUnavailableException($"{module} answered nothing");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new SourceUnavailableException($"{module} could not be reached: {e.Message}", e);
        }
    }
}

/// <summary><c>GET /api/shifts/shifts?from=&amp;to=</c>, read as the snapshots the events carry (without unit paths).</summary>
public sealed class ShiftsApiSource(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant,
    IOptions<NewsRoomOptions> options) : IShiftsSource
{
    private sealed record Member(string UserId, string RoleKey, bool IsLead, DateTimeOffset? CheckedInAt, DateTimeOffset? CheckedOutAt,
        DateTimeOffset? AbsentAt, string? Status);

    private sealed record Shift(int Id, int? SectionId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool Published,
        List<Member>? Rota, Guid? UnitId, bool Ended, DateTimeOffset? EndedAt);

    public async Task<IReadOnlyList<ShiftSnapshot>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var route = $"api/shifts/shifts?from={Time(from)}&to={Time(to)}";
        var shifts = await SourceCall.GetAsync<List<Shift>>(http, accessor, tenant, options.Value.ApiBaseUrl, "Shifts", route, ct);
        return
        [
            .. shifts.Select(s => new ShiftSnapshot(s.Id, s.UnitId, null, s.SectionId, s.StartsAt, s.EndsAt, s.Published,
                s.EndedAt ?? (s.Ended ? s.EndsAt : null), null,
                [
                    .. (s.Rota ?? []).Select(m => new ShiftMemberSnapshot(m.UserId, m.RoleKey, m.IsLead, m.CheckedInAt, m.CheckedOutAt,
                        m.AbsentAt, m.Status ?? ""))
                ]))
        ];
    }

    private static string Time(DateTimeOffset at) =>
        Uri.EscapeDataString(at.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
}

/// <summary><c>GET /api/content/contents?assigneeId=</c>: one page of the contents assigned to a person.</summary>
public sealed class ContentAssignmentsApi(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant,
    IOptions<NewsRoomOptions> options) : IContentAssignments
{
    /// <summary>Content's largest page.</summary>
    public const int PageSize = 200;

    private sealed record Summary(Guid Id, string? Stage);

    public async Task<AssignedContents> OfUserAsync(string userId, CancellationToken ct)
    {
        var route = $"api/content/contents?assigneeId={Uri.EscapeDataString(userId)}&take={PageSize}";
        var found = await SourceCall.GetAsync<List<Summary>>(http, accessor, tenant, options.Value.ApiBaseUrl, "Content", route, ct);
        return new AssignedContents([.. found.Select(c => new AssignedContent(c.Id, c.Stage ?? ""))], found.Count < PageSize);
    }
}
