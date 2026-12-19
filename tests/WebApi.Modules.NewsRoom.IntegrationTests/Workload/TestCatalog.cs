using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Workload;

/// <summary>
/// The host's work-item type catalog as the tests set it, and the service provider the closed-states source reads it from.
/// <see cref="Missing"/> stands for a host that has no catalog.
/// </summary>
public sealed class TestCatalog : IWorkItemTypeCatalog, IServiceProvider
{
    public List<ModuleWorkItemTypes> Modules { get; } = [];

    /// <summary>The catalog fails when read.</summary>
    public bool Down { get; set; }

    /// <summary>No catalog in the host.</summary>
    public bool Missing { get; set; }

    public Task<IReadOnlyList<ModuleWorkItemTypes>> ListAsync(CancellationToken ct = default) =>
        Down ? throw new InvalidOperationException("The module catalog could not be read.")
            : Task.FromResult<IReadOnlyList<ModuleWorkItemTypes>>([.. Modules]);

    public object? GetService(Type serviceType) =>
        !Missing && serviceType == typeof(IWorkItemTypeCatalog) ? this : null;

    /// <summary>Declares a module's type with these closed states.</summary>
    public TestCatalog Declare(string module, string type, params string[] closedStates)
    {
        Modules.Add(new ModuleWorkItemTypes(module, [new WorkItemTypeDefinition(type) { ClosedStates = closedStates }]));
        return this;
    }

    public ClosedWorkItemStatesSource Source(NewsRoomOptions options) =>
        new(this, Options.Create(options), NullLogger<ClosedWorkItemStatesSource>.Instance);

    /// <summary>What the modules on main declare (Content, NewsRoom, Elsa and Media manifests).</summary>
    public static TestCatalog AsOnMain() => new TestCatalog()
        .Declare("content", "content", "accepted")
        .Declare("content", "asset-withdrawn", "replaced", "put-back", "dismissed", "unpublished")
        .Declare("newsroom", "project", "Published", "Killed")
        .Declare("elsa", "decision", "answered", "cancelled")
        .Declare("elsa", "workflow-problem", "closed")
        .Declare("media", "rights-expiring", "Done")
        .Declare("media", "rights-expired", "Done");
}
