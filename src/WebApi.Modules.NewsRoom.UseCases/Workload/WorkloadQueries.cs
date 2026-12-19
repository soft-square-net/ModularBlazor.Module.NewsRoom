using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

/// <summary>How much open work each of these people has.</summary>
public sealed record QueryWorkloadQuery(IReadOnlyList<string>? UserIds) : IQuery<Result<WorkloadCounts>>;

/// <summary>Who is checked in now to a unit's shifts, and their open work.</summary>
public sealed record GetUnitWorkloadQuery(Guid UnitId) : IQuery<Result<UnitWorkload>>;

public sealed record UserWorkload(string UserId, int OpenItems);

/// <summary>One entry per distinct user asked about, in the order asked.</summary>
public sealed record WorkloadCounts(IReadOnlyList<UserWorkload> Items);

/// <summary><see cref="CheckedInAt"/> is the latest check-in among the person's running shifts of the unit.</summary>
public sealed record WorkloadPerson(string UserId, IReadOnlyList<string> RoleKeys, IReadOnlyList<int> ShiftIds,
    DateTimeOffset CheckedInAt, int OpenItems);

/// <summary>The least loaded first.</summary>
public sealed record UnitWorkload(Guid UnitId, IReadOnlyList<WorkloadPerson> People);

public sealed class QueryWorkloadHandler(IWorkloadStore store, ClosedWorkItemStatesSource closedStates)
    : IQueryHandler<QueryWorkloadQuery, Result<WorkloadCounts>>
{
    public const int MaxUsers = 200;

    public async ValueTask<Result<WorkloadCounts>> Handle(QueryWorkloadQuery query, CancellationToken ct)
    {
        var users = (query.UserIds ?? []).Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.Ordinal).ToList();
        if (users.Count is 0 or > MaxUsers || users.Any(u => u.Length > ShiftAttendance.UserIdMaxLength))
            return Result<WorkloadCounts>.Invalid(new ValidationError("userIds", $"Name 1 to {MaxUsers} users."));
        var counts = await store.OpenItemCountsAsync(users, await closedStates.GetAsync(ct), ct);
        return new WorkloadCounts([.. users.Select(u => new UserWorkload(u, counts.GetValueOrDefault(u)))]);
    }
}

public sealed class GetUnitWorkloadHandler(IWorkloadStore store, ProposalAccess access, IUnitLookup units,
    IOptions<NewsRoomOptions> options, ClosedWorkItemStatesSource closedStates, TimeProvider clock,
    ILogger<GetUnitWorkloadHandler> log)
    : IQueryHandler<GetUnitWorkloadQuery, Result<UnitWorkload>>
{
    public async ValueTask<Result<UnitWorkload>> Handle(GetUnitWorkloadQuery query, CancellationToken ct)
    {
        var unit = await units.RequireUnitAsync(query.UnitId, "unitId", log, ct);
        if (!unit.IsSuccess) return unit.As<UnitWorkload>();
        var path = unit.Value.Path;
        if (!await access.HasAsync(NewsRoomPermissions.Workflow, path, ct)
            && !await access.HasAsync(NewsRoomPermissions.Manage, path, ct)
            && !await access.HasAsync(NewsRoomPermissions.Moderate, path, ct))
            return Result<UnitWorkload>.Forbidden(
                $"This needs {NewsRoomPermissions.Workflow}, {NewsRoomPermissions.Manage} or {NewsRoomPermissions.Moderate} on unit " +
                $"{unit.Value.Id:N} or on one of its parent units.");

        // A shift whose end never arrived stops counting after a while, so nobody stays checked in for good.
        var endsAfter = clock.GetUtcNow() - TimeSpan.FromHours(Math.Max(0, options.Value.StaleAttendanceHours));
        var shifts = await store.RunningShiftsAsync(unit.Value.Id, endsAfter, ct);
        var present = (await store.AttendanceOfShiftsAsync([.. shifts.Select(s => s.ShiftId)], ct)).Where(a => a.Present).ToList();
        var counts = present.Count == 0
            ? new Dictionary<string, int>()
            : await store.OpenItemCountsAsync([.. present.Select(a => a.UserId).Distinct(StringComparer.Ordinal)],
                await closedStates.GetAsync(ct), ct);

        return new UnitWorkload(unit.Value.Id,
        [
            .. present.GroupBy(a => a.UserId, StringComparer.Ordinal)
                .Select(g => new WorkloadPerson(g.Key,
                    [.. g.SelectMany(a => a.RoleKeys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                    [.. g.Select(a => a.ShiftId).Order()], g.Max(a => a.CheckedInAt)!.Value, counts.GetValueOrDefault(g.Key)))
                .OrderBy(p => p.OpenItems).ThenBy(p => p.UserId, StringComparer.Ordinal)
        ]);
    }
}
