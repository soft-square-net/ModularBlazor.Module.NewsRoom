using Microsoft.Extensions.Logging;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>
/// Who may do what with a proposal. Permissions are checked on the scopes of the proposal's unit and its ancestors
/// (<see cref="UnitScopes.For"/>), so a grant on <c>unit:{department}</c> covers the Department's Sections; a tenant-wide
/// grant covers everything. A proposal the caller may not see is "not found", so ids tell nothing.
/// </summary>
public sealed class ProposalAccess(IAccessScopes access, IUnitLookup units, ILogger<ProposalAccess> log)
{
    public string? UserId => access.UserId is { Length: > 0 } me ? me : null;

    public Task<bool> HasAsync(string permission, string unitPath, CancellationToken ct) =>
        access.HasPermissionAsync(permission, UnitScopes.For(unitPath), ct);

    /// <summary>
    /// The author always sees their proposal. A moderator of its unit and the workflow see it once it has been submitted (a
    /// draft is only its author's).
    /// </summary>
    public async Task<bool> CanSeeAsync(Proposal proposal, CancellationToken ct) =>
        UserId == proposal.AuthorId
        || (proposal.State != ProposalState.Draft
            && (await HasAsync(NewsRoomPermissions.Moderate, proposal.UnitPath, ct)
                || await HasAsync(NewsRoomPermissions.Workflow, proposal.UnitPath, ct)));

    /// <summary>Success, or Forbidden naming what the caller lacks on the unit.</summary>
    public async Task<Result> RequireAsync(string permission, Guid unitId, string unitPath, CancellationToken ct) =>
        await HasAsync(permission, unitPath, ct)
            ? Result.Success()
            : Result.Forbidden($"This needs {permission} on unit {UnitPaths.Id(unitId)} or on one of its parent units.");

    /// <summary>
    /// The units the caller holds a permission in, for list filters: null when it is tenant-wide, else the units'
    /// 32-digit ids (empty: none).
    /// </summary>
    public async Task<IReadOnlyList<string>?> UnitIdsAsync(string permission, CancellationToken ct)
    {
        var scopes = await access.ScopesAsync(permission, ct);
        if (scopes.Contains(AccessScope.Tenant, StringComparer.OrdinalIgnoreCase)) return null;
        const string prefix = UnitScopes.Kind + ":";
        return
        [
            .. scopes.Where(s => s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(s => Guid.TryParse(s.AsSpan(prefix.Length), out var id) ? UnitPaths.Id(id) : null)
                .OfType<string>().Distinct(StringComparer.Ordinal)
        ];
    }

    /// <summary>
    /// The unit a proposal is filed under: 400 when the tenant has no such unit, 503 when Organization cannot answer, 403
    /// when the caller may not propose there.
    /// </summary>
    public async Task<Result<UnitInfo>> UnitToProposeInAsync(Guid unitId, CancellationToken ct)
    {
        UnitInfo? unit;
        try
        {
            unit = await units.FindAsync(unitId, ct);
        }
        catch (UnitLookupUnavailableException e)
        {
            log.LogWarning(e, "Unit {Unit} could not be read from Organization: {Reason}", unitId, e.Message);
            return Result<UnitInfo>.Unavailable($"The Organization unit could not be read ({e.Message}); try again later.");
        }
        if (unit is null)
            return Result<UnitInfo>.Invalid(new ValidationError("unitId", $"The tenant has no Organization unit {UnitPaths.Id(unitId)}."));
        var allowed = await RequireAsync(NewsRoomPermissions.Propose, unit.Id, unit.Path, ct);
        return allowed.IsSuccess ? unit : allowed.As<UnitInfo>();
    }
}
