using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Access;

/// <summary>Where the caller holds each NewsRoom permission, so a client can show only what will be accepted.</summary>
public sealed record GetMyAccessQuery : IQuery<Result<MyAccess>>;

/// <summary>One permission the caller holds: tenant-wide, or on these units (each covers the units below it).</summary>
public sealed record PermissionReach(string Permission, bool TenantWide, IReadOnlyList<Guid> UnitIds);

/// <summary>The caller and their NewsRoom permissions; one they hold nowhere is left out.</summary>
public sealed record MyAccess(string UserId, IReadOnlyList<PermissionReach> Permissions);

public sealed class GetMyAccessHandler(ProposalAccess access) : IQueryHandler<GetMyAccessQuery, Result<MyAccess>>
{
    public async ValueTask<Result<MyAccess>> Handle(GetMyAccessQuery query, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<MyAccess>.Unauthorized("Sign in first.");

        var held = new List<PermissionReach>();
        foreach (var permission in NewsRoomPermissions.All.Select(p => p.Name))
        {
            var units = await access.UnitIdsAsync(permission, ct); // null: tenant-wide
            if (units is null) held.Add(new PermissionReach(permission, true, []));
            else if (units.Count > 0) held.Add(new PermissionReach(permission, false, [.. units.Select(Guid.Parse)]));
        }
        return new MyAccess(me, held);
    }
}
