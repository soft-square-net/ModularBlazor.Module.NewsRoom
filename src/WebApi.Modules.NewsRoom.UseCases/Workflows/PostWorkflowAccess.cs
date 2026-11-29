using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

/// <summary>
/// Where the caller manages post workflows: everywhere (a tenant-wide <see cref="NewsRoomPermissions.Manage"/>), or for
/// the presses they hold it on (<c>press:{id}</c>). A grant on a unit says nothing here.
/// </summary>
public sealed record ManagedPresses(bool Tenant, IReadOnlySet<string> Presses)
{
    private const string PressPrefix = "press:";

    public static ManagedPresses From(IEnumerable<string> scopes)
    {
        var all = scopes.ToList();
        return new ManagedPresses(all.Contains(AccessScope.Tenant, StringComparer.OrdinalIgnoreCase),
            all.Where(s => s.StartsWith(PressPrefix, StringComparison.OrdinalIgnoreCase) && s.Length > PressPrefix.Length)
                .Select(s => s[PressPrefix.Length..]).ToHashSet(StringComparer.Ordinal));
    }

    public bool Anywhere => Tenant || Presses.Count > 0;

    /// <summary>May read an entry of this scope: an entry for every press is read by whoever manages some press.</summary>
    public bool CanSee(string pressId) => Tenant || (pressId == PostWorkflow.SystemPress ? Presses.Count > 0 : Presses.Contains(pressId));

    /// <summary>May change one: the entries for every press, and their default, are a tenant-wide manager's only.</summary>
    public bool CanChange(string pressId) => Tenant || (pressId != PostWorkflow.SystemPress && Presses.Contains(pressId));
}

public sealed class PostWorkflowAccess(IAccessScopes access)
{
    public string? UserId => access.UserId is { Length: > 0 } me ? me : null;

    public async Task<ManagedPresses> ManagedAsync(CancellationToken ct) =>
        ManagedPresses.From(await access.ScopesAsync(NewsRoomPermissions.Manage, ct));
}
