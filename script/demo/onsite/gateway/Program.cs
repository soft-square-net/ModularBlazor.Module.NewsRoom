// On-site demo gateway (DEVELOPMENT ONLY). One process, two ports, like the Aspire demo:
//   * CLIENT_PORT serves the published Blazor client (static files, index.html for app paths);
//   * GATEWAY_PORT serves Elsa Studio under /studio/elsa and forwards everything else to the core host, with the
//     routes of AppHost.cs (appsettings.json: ReverseProxy).
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

var builder = WebApplication.CreateBuilder(args);
var clientPort = builder.Configuration.GetValue("Ports:Client", 5070);
var gatewayPort = builder.Configuration.GetValue("Ports:Gateway", 5080);
builder.WebHost.UseUrls($"http://+:{clientPort}", $"http://+:{gatewayPort}");
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
var app = builder.Build();

StaticFileOptions Files(string folder) => new()
{
    FileProvider = new PhysicalFileProvider(Path.GetFullPath(folder)), ServeUnknownFileTypes = true,
    DefaultContentType = "application/octet-stream"
};
var client = Files(builder.Configuration["Apps:Client"] ?? "/app/apps/client");
var studio = Files(builder.Configuration["Apps:Studio"] ?? "/app/apps/studio");
var clientOrigin = $"http://localhost:{clientPort}";

// The Blazor client, on its own port.
app.MapWhen(c => c.Connection.LocalPort == clientPort, web =>
{
    web.UseStaticFiles(client);
    web.UseRouting();
    web.UseEndpoints(e => e.MapFallbackToFile("index.html", client));
});

// Elsa Studio, on the gateway's origin (beside /api/elsa/). Only the gateway itself and the client may frame it.
app.MapWhen(c => c.Connection.LocalPort == gatewayPort && c.Request.Path.StartsWithSegments("/studio/elsa"), web =>
{
    web.Use((c, next) =>
    {
        c.Request.PathBase = "/studio/elsa";
        c.Request.Path = c.Request.Path.Value!["/studio/elsa".Length..] is { Length: > 0 } rest ? rest : "/";
        c.Response.OnStarting(() =>
        {
            c.Response.Headers.ContentSecurityPolicy = new StringValues($"frame-ancestors 'self' {clientOrigin}");
            return Task.CompletedTask;
        });
        return next(c);
    });
    web.UseStaticFiles(studio);
    web.UseRouting();
    web.UseEndpoints(e => e.MapFallbackToFile("index.html", studio));
});

// Routing after the two branches: with the implicit one at the start, the proxy's catch-all would claim their paths.
app.UseRouting();
app.MapGet("/gateway/health", () => "ok");
app.MapReverseProxy();
app.Run();
