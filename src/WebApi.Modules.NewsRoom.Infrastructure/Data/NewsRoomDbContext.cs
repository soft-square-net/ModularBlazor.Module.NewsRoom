using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "newsroom" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// <para><see cref="UsesIntegrationEvents"/> maps the platform's integration outbox and inbox (tables
/// <c>integration_outbox</c> and <c>integration_inbox</c> in this schema; migration <c>IntegrationEvents</c>). A module
/// that neither publishes nor subscribes removes the override, that migration and <c>AddIntegrationEvents</c>.</para>
/// </summary>
public sealed class NewsRoomDbContext(DbContextOptions<NewsRoomDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "newsroom";

    protected override bool UsesIntegrationEvents => true;

    public DbSet<Proposal> Proposals => Set<Proposal>();

    public DbSet<PostProject> Projects => Set<PostProject>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        // Oracle maps an unbounded string to NVARCHAR2(2000). The form values are longer, and so can be an event in the
        // platform's outbox (a deep unit path, twenty categories and a note), which the platform leaves unbounded.
        if (Database.ProviderName == "Oracle.EntityFrameworkCore")
        {
            modelBuilder.Entity<Proposal>().Property(p => p.ValuesJson).HasColumnType("NCLOB");
            modelBuilder.Entity<OutboxMessage>().Property(m => m.Envelope).HasColumnType("NCLOB");
        }
    }
}
