using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Live;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>
    /// Everything the module registers, in the module's own container (never the host's): settings, data access, any
    /// services the use cases share, and the mediator with every handler.
    /// </summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<NewsRoomOptions>(settings.GetSection("NewsRoom"));
        services.AddInfrastructureServices();

        services.AddScoped<ProposalAccess>();
        services.AddScoped<ProjectAccess>();
        services.AddScoped<ProjectChoices>();
        services.AddScoped<soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing.CategoryTerms>();
        services.AddScoped<DraftPosts>();
        services.AddScoped<ProjectViews>();
        services.AddScoped<PostWorkflowAccess>();
        services.AddScoped<PostWorkflowChoices>();
        services.AddScoped<BindingAnnouncer>();
        services.AddScoped<WorkloadProjector>();
        // Which work-item states are closed: each module's declared ones (the host's catalog) plus the setting's.
        services.AddScoped<ClosedWorkItemStatesSource>();
        // Who may open a unit's board (the manifest's live topic).
        services.AddScoped<ILiveScopeResolver, BoardScopes>();
        services.TryAddSingleton(TimeProvider.System);

        // The outbox: newsroom.* events are added by the save that makes the change (domain events, not the mediator).
        services.AddScoped<IDomainEventHandler<ProposalWasSubmitted>, SubmittedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProposalWasDecided>, DecidedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectStateWasChanged>, ProjectStateToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectWasAssigned>, ProjectAssignedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectWasReady>, ProjectReadyToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectDetailsWereChanged>, ProjectDetailsToOutbox>();

        // Integration event handlers, by event type pattern; the same patterns are the manifest's Subscriptions.
        services.AddIntegrationHandler<UnitMovedHandler>(UnitMovedHandler.Pattern);
        services.AddIntegrationHandler<PostStateChangedHandler>(PostStateChangedHandler.Pattern);
        services.AddIntegrationHandler<PostUnpublishedHandler>(PostUnpublishedHandler.Pattern);
        services.AddIntegrationHandler<PostCategoriesChangedHandler>(PostCategoriesChangedHandler.Pattern);
        foreach (var pattern in ShiftEventsHandler.Patterns) services.AddIntegrationHandler<ShiftEventsHandler>(pattern);
        services.AddIntegrationHandler<WorkItemAssignedHandler>(WorkItemAssignedHandler.Pattern);
        services.AddIntegrationHandler<WorkItemStateHandler>(WorkItemStateHandler.Pattern);
        services.AddIntegrationHandler<WorkItemRemovedHandler>(WorkItemRemovedHandler.Pattern);
        foreach (var pattern in ContentRemovedHandler.Patterns) services.AddIntegrationHandler<ContentRemovedHandler>(pattern);
        // NewsRoom's own events, delivered back after their commit, for the live boards.
        foreach (var pattern in LiveNudgeHandler.Patterns) services.AddIntegrationHandler<LiveNudgeHandler>(pattern);

        services.AddMediatorSourceGen();
        return services;
    }
}
