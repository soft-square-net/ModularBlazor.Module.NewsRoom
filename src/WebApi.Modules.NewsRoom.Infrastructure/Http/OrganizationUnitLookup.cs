using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;

/// <summary>
/// <see cref="IUnitLookup"/> over Organization's local read API (the deployment's replica of the org tree), through the
/// gateway (<c>{NewsRoom:ApiBaseUrl}/api/organization/local/units/...</c>) with <see cref="HttpUnitDirectory"/>, never in
/// process, as the caller. Asked only when something is given or matched to a unit, so nothing is cached. A unit outside the
/// tenant (one of its root's read-only ancestors) counts as unknown.
/// </summary>
public sealed class OrganizationUnitLookup(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant,
    IOptions<NewsRoomOptions> options) : IUnitLookup
{
    public const string Route = "/api/organization/";

    public Task<UnitInfo?> FindAsync(Guid unitId, CancellationToken ct) =>
        AskAsync(async directory => await directory.GetAsync(unitId, ct) is { InTenant: true } found ? Info(found) : null, ct);

    public Task<IReadOnlyList<UnitInfo>> ListAsync(CancellationToken ct) =>
        AskAsync<IReadOnlyList<UnitInfo>>(async directory =>
            [.. (await directory.ListAsync(ct)).Where(u => u.InTenant).Select(Info).OrderBy(u => u.Path, StringComparer.Ordinal)], ct);

    private static UnitInfo Info(DirectoryUnitDto u) =>
        new(u.Id, u.Path, u.TypeKey, u.Tags ?? [], u.Categories ?? [], u.NameEn, u.NameAr);

    private async Task<T> AskAsync<T>(Func<HttpUnitDirectory, Task<T>> ask, CancellationToken ct)
    {
        var baseUrl = CallerRequest.Gateway(options.Value.ApiBaseUrl)
                      ?? throw new UnitLookupUnavailableException("NewsRoom:ApiBaseUrl is not set to an http(s) address");
        try
        {
            // A typed client is a new HttpClient each time it is resolved, so its address and headers are this call's.
            if (http.BaseAddress is null)
            {
                http.BaseAddress = new Uri(baseUrl + Route);
                http.DefaultRequestHeaders.CopyCaller(accessor, tenant);
            }
            return await ask(new HttpUnitDirectory(http));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new UnitLookupUnavailableException($"Organization could not be reached: {e.Message}", e);
        }
    }
}
