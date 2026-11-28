using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.NewsRoom.Testing;

/// <summary>
/// A <see cref="NewsRoomDbContext"/> as the platform builds it for a request: with the domain event dispatcher, the
/// module's outbox handlers and the platform's outbox, so a save writes the <c>newsroom.*</c> events with the change.
/// </summary>
public static class NewsRoomContexts
{
    public static NewsRoomDbContext Create(DbContextOptionsBuilder<NewsRoomDbContext> options, string? tenantId)
    {
        IIntegrationEvents? events = null;
        var services = new ServiceCollection();
        services.AddScoped<DomainEventDispatcher>();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddScoped(_ => events!);
        services.AddScoped<IDomainEventHandler<ProposalWasSubmitted>, SubmittedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProposalWasDecided>, DecidedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectStateWasChanged>, ProjectStateToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectWasAssigned>, ProjectAssignedToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectWasReady>, ProjectReadyToOutbox>();
        services.AddScoped<IDomainEventHandler<ProjectDetailsWereChanged>, ProjectDetailsToOutbox>();
        options.UseApplicationServiceProvider(services.BuildServiceProvider().CreateScope().ServiceProvider);

        var context = new NewsRoomDbContext(options.Options, new TestTenant(tenantId));
        events = EventsFor(context);
        return context;
    }

    /// <summary>The platform's publisher on a context: what it publishes is saved with the context's next save.</summary>
    public static IIntegrationEvents EventsFor(NewsRoomDbContext context) =>
        new IntegrationEvents<NewsRoomDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<NewsRoomDbContext>(new IntegrationEventsOptions { Source = "newsroom" }));

    private sealed class TestTenant(string? id) : ITenantContext
    {
        public TenantInfo? Tenant { get; } = id is null ? null : new TenantInfo(id, id, TenantStatus.Active, [], "", "newsroom_tests");
        public string? ResolvedBy => "test";
    }
}
