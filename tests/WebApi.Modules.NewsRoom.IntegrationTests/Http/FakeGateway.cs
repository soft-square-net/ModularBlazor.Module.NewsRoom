using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Http;

/// <summary>The gateway as an <see cref="HttpMessageHandler"/>: it answers by path and remembers what was asked.</summary>
public sealed class FakeGateway(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<(HttpMethod Method, string Path, string? Authorization, string? Tenant, string? Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add((request.Method, request.RequestUri!.AbsolutePath,
            request.Headers.TryGetValues("Authorization", out var authorization) ? authorization.Single() : null,
            request.Headers.TryGetValues(soft.square.net.WebApi.Contracts.Tenancy.TenancyNames.Header, out var tenant) ? tenant.Single() : null,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
        return answer(request);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK, string type = "application/json") =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, type) };

    /// <summary>The caller's request, whose token and tenant the module forwards.</summary>
    public static IHttpContextAccessor Caller()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer caller-token";
        context.Request.Headers[soft.square.net.WebApi.Contracts.Tenancy.TenancyNames.Header] = "acme";
        return new HttpContextAccessor { HttpContext = context };
    }
}
