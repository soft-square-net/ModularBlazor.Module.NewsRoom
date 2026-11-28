# Clean Architecture in this module

This module follows [Ardalis Clean Architecture](https://github.com/ardalis/CleanArchitecture), adapted to what a
ModularBlazor runtime module is: an assembly set that the host loads into a collectible load context, maps under
`/api/newsroom`, and can unload again. The layout comes from the platform's Content module.

## The layers

```
src/
  NewsRoom.Contracts/                      the public contract: newsroom.* event records (BCL only, a NuGet package)
  WebApi.Modules.NewsRoom.Core/            Core       (ModuleLayer Domain)
    ProposalAggregate/Proposal.cs            the aggregate: state machine, rules (DomainException), private setters
    ProposalAggregate/ProposalDomainEvents.cs  what a submission or a decision raises
    ProposalAggregate/Specifications/        by id, an author's page, the moderation queue, a unit subtree
  WebApi.Modules.NewsRoom.UseCases/        UseCases   (ModuleLayer Application)
    NewsRoomPermissions.cs NewsRoomOptions.cs ResultExtensions.cs
    Behaviors/LoggingBehavior.cs             Mediator pipeline behaviour
    Proposals/                               one file per command (and the queries), DTOs, ProposalAccess
    Forms/ Units/                            what UseCases needs from DynamicFields and Organization; the org event handler
    Events/                                  domain events to the outbox
  WebApi.Modules.NewsRoom.Infrastructure/  Infrastructure
    Data/NewsRoomDbContext.cs              a TenantDbContext (schema "newsroom", tenant filter, domain events, outbox)
    Data/Config/ProposalConfiguration.cs     one IEntityTypeConfiguration per entity
    Data/Migrations/<Provider>/              one migration set per database engine
    Http/                                    DynamicFieldsProposalForm, OrganizationUnitLookup (through the gateway)
    InfrastructureServiceExtensions.cs       AddInfrastructureServices()
  WebApi.Modules.NewsRoom.Web/             Web: the entry assembly and composition root (ModuleLayer Module)
    NewsRoomModule.cs                      IRuntimeModule: manifest, permissions, settings, subscriptions
    Configurations/                          ServiceConfigs (all registrations), MediatorConfig
    NewsRoomRoutes.cs                      the only ICarterModule: the route table
    Proposals/                               one endpoint class per route (REPR)
    Extensions/                              ResultExtensions (Result -> HTTP), NewsRoomProblemsFilter
tests/
  WebApi.Modules.NewsRoom.UnitTests/       Core rules; UseCases handlers with NSubstitute
  WebApi.Modules.NewsRoom.IntegrationTests/ the DbContext and outbox on SQLite; the HTTP clients on a fake gateway
  WebApi.Modules.NewsRoom.MigrationTests/  every migration on the four engines (Docker)
  Module.NewsRoom.Tests/                   the client's translations and stylesheet
```

| Layer | Holds | Knows about |
| --- | --- | --- |
| Core | Aggregates and their rules (throwing `DomainException`), entity specifications | the platform's SharedKernel (`AggregateRoot`, `IRepository`) and Ardalis.Specification |
| UseCases | One folder per use case: a command or query and its handler, returning an `Ardalis.Result`; DTOs; permissions; settings | Core; the platform's contracts (`IAccessScopes`, `IIntegrationEvents`); Mediator.Abstractions |
| Infrastructure | EF Core: the DbContext, mappings, migrations; the HTTP calls to other modules | Core, UseCases; the platform's data layer (`TenantDbContext`, `EfRepository`) |
| Web | The module entry, registrations, routes, endpoints, HTTP mapping of results | everything above; ASP.NET Core, Carter, the Mediator source generator |

## Dependency rules

```
Core  <-  UseCases  <-  Infrastructure  <-  Web
```

- Core references nothing of the module. UseCases references Core and NewsRoom.Contracts. Infrastructure references
  Core and UseCases, whose interfaces to other modules it implements over HTTP.
- Web references UseCases and Infrastructure and is the only place that wires them together (`ServiceConfigs`).
- UseCases never touches EF Core: handlers get `IRepository<T>` / `IReadRepository<T>` (the platform registers EF
  repositories for them) and query with specifications from Core.
- Endpoints contain no logic: bind the request, `ISender.Send` a command or query, map the `Result` to HTTP.
- Repositories save immediately (`AddAsync`, `UpdateAsync`, `DeleteAsync`); there is no unit of work. Domain events
  (raised with `Raise(...)` in an aggregate, handled by an `IDomainEventHandler<T>`) go through the platform's
  `TenantDbContext` dispatcher in the same save, not through the mediator.
- Failures a caller should see are `Result` statuses: `NotFound` (404), `Forbidden` (403), `Unauthorized` (401),
  `Conflict` (409), `Invalid` (400; 422 with `problems` when DynamicFields refuses the values), `Unavailable` (503). A broken domain rule is a `DomainException`; `NewsRoomProblemsFilter` turns it,
  and EF concurrency conflicts, into 409 problems.
- Optimistic concurrency: an aggregate that callers edit carries a `Version` (a concurrency token); edits and deletes
  send back the version they read.

### Rules that come from the platform

- **No module type in a host-wide cache.** Do not inject `ILogger<T>` with a module type `T` (the host's logger
  factory caches by type): take `ILoggerFactory` and create the logger by name, as `LoggingBehavior` does. Register
  module services in `ConfigureServices` (the module's own container), never in the host's.
- **Host-shared packages are compile-only.** The Module SDK references WebApi.Contracts, SharedKernel, Data, EF Core,
  Ardalis.Specification and Carter with `ExcludeAssets=runtime`; the host provides them. Never ship a copy.
- **Private packages are fine when they keep no host-side state.** Mediator (source-generated: its handler table is
  code in the Web assembly) and Ardalis.Result are copied into the module output and unload with it. Avoid packages
  the host already ships (FluentValidation, for example): the module would share the host's copy and its caches.
- **Only the entry assembly is scanned.** The runtime maps the `ICarterModule` types of the assembly that holds the
  `IRuntimeModule`, which is Web, so endpoints live there.
- **Check that it unloads.** After the module has served requests, `POST /api/admin/modules/newsroom/unload` and
  then `GET /api/admin/modules/unloading` should come back empty within a few seconds.

## Adding a feature

A new action on proposals:

1. **Core**: the rule on the aggregate, throwing `DomainException` when not allowed; raise a domain event if others must
   hear of it. A new query shape is a specification in `ProposalAggregate/Specifications`.
2. **UseCases**: a command (`ICommand<Result<ProposalDto>>`) and its handler in `Proposals/`. Load the proposal with
   `OwnAsync` or `ModeratedAsync`, which check who is asking and the version they read.
3. **Web**: an `IEndpoint` in `Proposals/` with a static `HandleAsync`, then one line in `NewsRoomRoutes`. Name it
   `NewsRoom_<Operation>`: generated clients take their method names from it.
4. **Events**: a published event is a record in `NewsRoom.Contracts` (raise the package's version) and an
   `IDomainEventHandler` in `UseCases/Events` that publishes it, registered in `ServiceConfigs`. It never saves.
5. **Infrastructure**, if the model changed: the mapping in `Data/Config`, then a migration for every provider (see the
   README). On Oracle an unbounded string needs `NCLOB`.
6. **Client**: export the OpenAPI document again and build. Pages inherit `NewsRoomPageBase`; every text is
   `L["English"]` with an entry in `i18n/ar.json`.
7. **Tests**: the rule in `UnitTests/Core`, the handler in `UnitTests/UseCases`, mappings and specifications in
   `IntegrationTests`.

Handlers are found by the Mediator source generator at compile time; there is nothing to register. Services that
several handlers share are registered in `ServiceConfigs`.
