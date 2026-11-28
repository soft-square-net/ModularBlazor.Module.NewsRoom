using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure;

public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// The module's data access, in the module's own container: the tenant DbContext, and through it
    /// <c>IRepository&lt;T&gt;</c> / <c>IReadRepository&lt;T&gt;</c> for every aggregate root (Proposal, PostProject, WorkflowBinding, RoutingRule), the workload read model's store and the
    /// domain event dispatcher. The connection comes from the tenant, so there is no connection string here.
    /// <para>Integration events: <c>IIntegrationEvents</c> (publish through the outbox), the after-commit sender, the
    /// outbox sweeper and the inbox the host delivers subscribed events to. All in the module's container, so they stop
    /// with the module.</para>
    /// <para>The calls to other modules, through the gateway and as the caller: the proposal form (DynamicFields) and the
    /// Organization units. The inbox handler of <c>org.unit-moved.v1</c> is registered here too.</para>
    /// </summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddTenantDbContext<NewsRoomDbContext>();
        services.AddIntegrationEvents<NewsRoomDbContext>(o => o.Source = "newsroom");

        services.AddHttpContextAccessor();
        services.AddHttpClient<IProposalForm, DynamicFieldsProposalForm>(client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddHttpClient<IUnitLookup, OrganizationUnitLookup>(client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddHttpClient<IPostKinds, DynamicFieldsPostKinds>(client => client.Timeout = TimeSpan.FromSeconds(10));
        // Longer: creating a post is not repeated blindly, so a slow answer is worth waiting for.
        services.AddHttpClient<IContentPosts, ContentPostsApi>(client => client.Timeout = ContentPostsApi.Timeout);
        services.AddScoped<IProjectSaves, ProjectSaves>();
        services.AddScoped<IWorkloadStore, WorkloadStore>();
        // Only reconciliation reads Shifts and Content's lists.
        services.AddHttpClient<IShiftsSource, ShiftsApiSource>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<IContentAssignments, ContentAssignmentsApi>(client => client.Timeout = TimeSpan.FromSeconds(10));
        return services;
    }
}
