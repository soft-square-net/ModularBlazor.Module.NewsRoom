using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using soft.square.net.WebApi.Modules.NewsRoom.Web.Configurations;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web;

/// <summary>
/// The module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in
/// <see cref="NewsRoomRoutes"/>, mapped under <c>/api/newsroom</c>. Tenant data, schema "newsroom".
/// </summary>
public sealed class NewsRoomModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("newsroom", "NewsRoom", "0.1.0", "newsroom")
    {
        Description = "NewsRoom: story proposals filed under organization units, and their moderation.",
        // ApiBaseUrl is the gateway, for DynamicFields (the proposal form) and Organization (the units).
        DefaultSettings = new Dictionary<string, string?> { ["NewsRoom:MaxPageSize"] = "100", ["NewsRoom:ApiBaseUrl"] = "" },
        Permissions = NewsRoomPermissions.All,
        // Integration event patterns this module handles: the host binds the module's queue to them at install.
        Subscriptions = [UnitMovedHandler.Pattern]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
