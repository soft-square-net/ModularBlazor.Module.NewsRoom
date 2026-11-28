using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;

/// <summary>A call to another module through the gateway is made as the caller: their access token and tenant.</summary>
internal static class CallerRequest
{
    /// <summary>The gateway's address without a trailing slash; null when the setting is not an absolute http(s) address.</summary>
    public static string? Gateway(string? baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? baseUrl.TrimEnd('/')
            : null;

    public static void CopyCaller(this System.Net.Http.Headers.HttpRequestHeaders headers, IHttpContextAccessor accessor,
        ITenantContext tenant)
    {
        var incoming = accessor.HttpContext?.Request;
        if (incoming?.Headers.Authorization.ToString() is { Length: > 0 } authorization)
            headers.TryAddWithoutValidation("Authorization", authorization);
        var tenantId = incoming?.Headers[TenancyNames.Header].ToString() is { Length: > 0 } header ? header : tenant.TenantId;
        if (tenantId is not null) headers.TryAddWithoutValidation(TenancyNames.Header, tenantId);
    }
}
