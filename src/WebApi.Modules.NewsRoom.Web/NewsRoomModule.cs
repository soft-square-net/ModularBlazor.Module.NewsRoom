using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Live;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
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
        Description = "NewsRoom: story proposals filed under organization units, their moderation, and the post projects they become.",
        // ApiBaseUrl is the gateway, for DynamicFields (the proposal form, the post kinds), Organization, Content and Shifts.
        DefaultSettings = new Dictionary<string, string?>
        {
            ["NewsRoom:MaxPageSize"] = "100",
            ["NewsRoom:ApiBaseUrl"] = "",
            ["NewsRoom:MaxProjectsPerApproval"] = "10",
            ["NewsRoom:SectionTypeKey"] = "section",
            ["NewsRoom:DraftLeaseSeconds"] = "90",
            ["NewsRoom:ClosedWorkItemStates"] = NewsRoomOptions.DefaultClosedWorkItemStates,
            ["NewsRoom:NotWorkItemTypes"] = NewsRoomOptions.DefaultNotWorkItemTypes,
            ["NewsRoom:StaleAttendanceHours"] = "12"
        },
        Permissions = NewsRoomPermissions.All,
        WorkItemTypes = [ProjectWorkItem.Type],
        // Integration event patterns this module handles: the host binds the module's queue to them at install.
        Subscriptions =
        [
            UnitMovedHandler.Pattern, PostStateChangedHandler.Pattern, PostUnpublishedHandler.Pattern, PostCategoriesChangedHandler.Pattern,
            .. ShiftEventsHandler.Patterns, WorkItemAssignedHandler.Pattern, WorkItemStateHandler.Pattern,
            WorkItemRemovedHandler.Pattern, .. ContentRemovedHandler.Patterns, .. LiveNudgeHandler.Patterns
        ],
        // A unit's board: what changed under the unit, for whoever works on it there or above.
        LiveTopics =
        [
            LiveTopic.AnyOf(NewsRoomLive.BoardKind, NewsRoomPermissions.Moderate, NewsRoomPermissions.Projects,
                NewsRoomPermissions.Workflow, NewsRoomPermissions.Manage)
        ]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
