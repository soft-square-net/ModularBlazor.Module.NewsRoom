namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

/// <summary>An Organization unit as NewsRoom needs it: its path, for the scopes, and its type (a project's unit is a Section).</summary>
public sealed record UnitInfo(Guid Id, string Path, string? TypeKey = null, IReadOnlyList<string>? Tags = null,
    IReadOnlyList<string>? Categories = null, string? NameEn = null, string? NameAr = null);

/// <summary>
/// The current tenant's Organization units, read from the deployment's directory (Organization's local read API, over
/// HTTP, as the caller).
/// </summary>
public interface IUnitLookup
{
    /// <summary>
    /// The unit; null when the tenant has no such unit (an ancestor of the tenant's root unit counts as none). Throws
    /// <see cref="UnitLookupUnavailableException"/> when Organization cannot answer.
    /// </summary>
    Task<UnitInfo?> FindAsync(Guid unitId, CancellationToken ct);

    /// <summary>The tenant's units, by path. Throws like <see cref="FindAsync"/>.</summary>
    Task<IReadOnlyList<UnitInfo>> ListAsync(CancellationToken ct);
}

/// <summary>Organization's directory could not be reached, or refused the call (the API answers 503).</summary>
public sealed class UnitLookupUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
