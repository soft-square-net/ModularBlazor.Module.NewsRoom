using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Messaging;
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
        services.AddScoped<DraftPosts>();
        services.TryAddSingleton(TimeProvider.System);

        // The outbox: newsroom.* events are added by the save that makes the change (domain events, not the mediator).
        services.AddScoped<IDomainEventHandler<ProposalWasSubmitted>, SubmittedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProposalWasDecided>, DecidedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectStateWasChanged>, ProjectStateToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectWasAssigned>, ProjectAssignedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectWasReady>, ProjectReadyToOutbox>();

        // Integration event handlers, by event type pattern; the same patterns are the manifest's Subscriptions.
        services.AddIntegrationHandler<UnitMovedHandler>(UnitMovedHandler.Pattern);
        services.AddIntegrationHandler<PostStateChangedHandler>(PostStateChangedHandler.Pattern);
        services.AddIntegrationHandler<PostCategoriesChangedHandler>(PostCategoriesChangedHandler.Pattern);

        services.AddMediatorSourceGen();
        return services;
    }
}
