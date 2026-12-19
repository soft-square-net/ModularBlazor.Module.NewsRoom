using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

/// <summary>The states one module declares closed for one type of its work items.</summary>
public sealed record DeclaredClosedStates(string Module, string Type, IReadOnlyList<string> States);

/// <summary>
/// The work-item states that are no longer anyone's open work: those each owning module declares closed in its manifest
/// (<see cref="WorkItemTypeDefinition.ClosedStates"/>, the same list "My work" uses), plus the <c>module:state</c> values of
/// the setting <c>NewsRoom:ClosedWorkItemStates</c> (for a tenant pipeline's own final stages, or a module that declares none).
/// </summary>
public sealed record ClosedWorkItemStates(IReadOnlyList<string> StateKeys, IReadOnlyList<DeclaredClosedStates> Declared)
{
    /// <summary>Nothing is closed: every state counts.</summary>
    public static ClosedWorkItemStates None { get; } = new([], []);

    /// <summary>Only the setting's <c>module:state</c> values.</summary>
    public static ClosedWorkItemStates Of(IReadOnlyList<string> stateKeys) => new(stateKeys, []);
}

/// <summary>
/// Reads <see cref="ClosedWorkItemStates"/> when asked, so a module installed or upgraded since covers its items at once.
/// The host's catalog lists only the modules of the pool it runs in; a module that runs only in another pool is covered by
/// the setting alone. Without the catalog (an older host) or when it fails, the setting is used alone.
/// </summary>
public sealed class ClosedWorkItemStatesSource(IServiceProvider services, IOptions<NewsRoomOptions> options,
    ILogger<ClosedWorkItemStatesSource> log)
{
    public async Task<ClosedWorkItemStates> GetAsync(CancellationToken ct)
    {
        var keys = options.Value.ClosedStateKeys();
        if (services.GetService<IWorkItemTypeCatalog>() is not { } catalog) return ClosedWorkItemStates.Of(keys);

        try
        {
            var declared = (await catalog.ListAsync(ct))
                .SelectMany(m => m.Types
                    .Where(t => t.ClosedStates.Count > 0)
                    .Select(t => new DeclaredClosedStates(m.ModuleId, t.Type, [.. t.ClosedStates.Distinct(StringComparer.Ordinal)])))
                .ToList();
            return new ClosedWorkItemStates(keys, declared);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "The work-item type catalog could not be read; only NewsRoom:ClosedWorkItemStates closes work items.");
            return ClosedWorkItemStates.Of(keys);
        }
    }
}
