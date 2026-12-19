using System.Text.Json;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.Shifts.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Workload;

/// <summary>
/// The politics desk's day as NewsRoom hears it from Shifts: a morning shift (06:00 to 14:00) hands over to an evening
/// shift (14:00 to 22:00), with the events Shifts publishes for it (the same day as the Shifts module's
/// <c>DeskHandoverDay</c> scenario). People come early and late, the desk steps out and back, the evening team arrives
/// before the morning leaves, and the clock ends the morning. At each moment the unit's workload lists exactly who is on
/// duty, which is what NewsRoom offers when work is handed to someone; the stream delivered late, twice and shuffled
/// ends the same way.
/// </summary>
public sealed class ShiftDayWorkloadTests : IDisposable
{
    private const int Morning = 1;
    private const int Evening = 2;

    private readonly ProjectScenario _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset At(int hour, int minute = 0) => new(2026, 11, 28, hour, minute, 0, TimeSpan.Zero);

    private void Go(DateTimeOffset at) => _world.Clock.Advance(at - _world.Clock.GetUtcNow());

    private static ShiftMemberSnapshot Member(string user, string role, bool lead = false, DateTimeOffset? inAt = null,
        DateTimeOffset? outAt = null, string status = "expected") =>
        new(user, role, lead, inAt, outAt, null, status);

    private static ShiftSnapshot MorningShift(params ShiftMemberSnapshot[] members) =>
        new(Morning, Politics, PathOf(Politics), null, At(6), At(14), true, null, null, members);

    private static ShiftSnapshot EveningShift(params ShiftMemberSnapshot[] members) =>
        new(Evening, Politics, PathOf(Politics), null, At(14), At(22), true, null, null, members);

    private static ShiftCheckedIn In(int shift, string user, string role, DateTimeOffset at, string status, string? by = null) =>
        new(shift, Politics, user, [role], at, by ?? user, status);

    private static ShiftCheckedOut Out(int shift, string user, DateTimeOffset at, bool automatic, string status) =>
        new(shift, Politics, user, at, automatic ? ShiftsEvents.ClockActor : user, automatic, status);

    /// <summary>What Shifts publishes during the day, in the order it happens: (type, data, when).</summary>
    private static (string Type, object Data, DateTimeOffset At)[] TheDay() =>
    [
        (ShiftsEvents.Published, new ShiftPublished(MorningShift(
            Member("mona", "manager", lead: true), Member("dina", "desk"), Member("erin", "editor"))), At(5)),
        (ShiftsEvents.Published, new ShiftPublished(EveningShift(
            Member("magdi", "manager", lead: true), Member("sami", "desk"), Member("wafa", "editor"))), At(5)),
        (ShiftsEvents.CheckedIn, In(Morning, "dina", "desk", At(5, 40), "present"), At(5, 40)),
        (ShiftsEvents.CheckedIn, In(Morning, "mona", "manager", At(6, 20), "late"), At(6, 20)),
        (ShiftsEvents.CheckedIn, In(Morning, "erin", "editor", At(7, 30), "late"), At(7, 30)),
        (ShiftsEvents.CheckedOut, Out(Morning, "dina", At(12), automatic: false, "left-early"), At(12)),
        (ShiftsEvents.CheckedIn, In(Morning, "dina", "desk", At(12, 30), "present"), At(12, 30)),
        (ShiftsEvents.CheckedIn, In(Evening, "sami", "desk", At(13, 40), "present"), At(13, 40)),
        (ShiftsEvents.CheckedIn, In(Evening, "magdi", "manager", At(13, 55), "present"), At(13, 55)),
        (ShiftsEvents.CheckedIn, In(Evening, "wafa", "editor", At(14, 5), "present", by: "magdi"), At(14, 5)),
        (ShiftsEvents.CheckedOut, Out(Morning, "mona", At(14, 15), automatic: true, "late"), At(14, 15)),
        (ShiftsEvents.CheckedOut, Out(Morning, "dina", At(14, 15), automatic: true, "present"), At(14, 15)),
        (ShiftsEvents.CheckedOut, Out(Morning, "erin", At(14, 15), automatic: true, "late"), At(14, 15)),
        (ShiftsEvents.Ended, new ShiftEnded(MorningShift(
            Member("mona", "manager", true, At(6, 20), At(14, 15), "late"),
            Member("dina", "desk", false, At(5, 40), At(14, 15), "present"),
            Member("erin", "editor", false, At(7, 30), At(14, 15), "late")) with { EndedAt = At(14, 16) }, ShiftsEvents.ClockActor, At(14, 16)), At(14, 16))
    ];

    private async Task DeliverAsync(string type, object data, DateTimeOffset at)
    {
        await using var db = _world.Db();
        var envelope = new IntegrationEnvelope(Guid.NewGuid(), type, "acme", "shift:x", at, "c", type.Split('.')[0],
            JsonSerializer.SerializeToElement(data, data.GetType(), IntegrationEnvelope.JsonOptions), UnitPath: PathOf(Politics));
        var projector = new WorkloadProjector(new Infrastructure.Data.WorkloadStore(db));
        IIntegrationEventHandler handler = type.StartsWith("shifts.", StringComparison.Ordinal)
            ? new ShiftEventsHandler(projector)
            : new WorkItemAssignedHandler(projector);
        await handler.HandleAsync(envelope, Ct);
        await db.SaveChangesAsync(Ct); // one save per event, as the platform's inbox does it
    }

    /// <summary>Delivers the day's events that happened up to <paramref name="until"/> (from <paramref name="from"/> on), and moves the clock there.</summary>
    private async Task LiveUntilAsync(DateTimeOffset until, DateTimeOffset? from = null)
    {
        foreach (var (type, data, at) in TheDay().Where(e => e.At <= until && (from is null || e.At > from)))
            await DeliverAsync(type, data, at);
        Go(until);
    }

    private async Task<Result<UnitWorkload>> UnitAsync(Guid unit)
    {
        _world.User = "elsa"; // the workflow engine, which asks whom to hand work to
        return await _world.RequestAsync(r => new GetUnitWorkloadHandler(r.Workload, r.ProposalAccess, _world.Units,
                Microsoft.Extensions.Options.Options.Create(_world.Options), TestCatalog.AsOnMain().Source(_world.Options), _world.Clock,
                NullLogger<GetUnitWorkloadHandler>.Instance)
            .Handle(new GetUnitWorkloadQuery(unit), Ct));
    }

    private async Task<string[]> OnDutyAsync() => [.. (await UnitAsync(Politics)).Value.People.Select(p => p.UserId).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task AtEveryMomentOfTheDayTheUnitListsExactlyWhoIsOnDuty()
    {
        await LiveUntilAsync(At(5, 30));
        (await OnDutyAsync()).ShouldBeEmpty(); // both shifts published, nobody checked in

        await LiveUntilAsync(At(5, 45), At(5, 30));
        (await OnDutyAsync()).ShouldBe(["dina"]); // early, before the shift starts

        await LiveUntilAsync(At(7, 45), At(5, 45));
        (await OnDutyAsync()).ShouldBe(["dina", "erin", "mona"]);

        await LiveUntilAsync(At(12, 15), At(7, 45));
        (await OnDutyAsync()).ShouldBe(["erin", "mona"]); // the desk stepped out

        await LiveUntilAsync(At(12, 45), At(12, 15));
        (await OnDutyAsync()).ShouldBe(["dina", "erin", "mona"]); // and came back

        await LiveUntilAsync(At(13, 45), At(12, 45));
        var handover = (await UnitAsync(Politics)).Value.People;
        handover.Select(p => p.UserId).Order(StringComparer.Ordinal).ShouldBe(["dina", "erin", "mona", "sami"]);
        handover.Single(p => p.UserId == "sami").ShiftIds.ShouldBe([Evening]);
        handover.Single(p => p.UserId == "dina").CheckedInAt.ShouldBe(At(12, 30)); // the latest check-in counts

        await LiveUntilAsync(At(14, 10), At(13, 45));
        (await OnDutyAsync()).ShouldBe(["dina", "erin", "magdi", "mona", "sami", "wafa"]); // the grace: both teams

        await LiveUntilAsync(At(14, 20), At(14, 10));
        var evening = (await UnitAsync(Politics)).Value.People;
        evening.Select(p => p.UserId).Order(StringComparer.Ordinal).ShouldBe(["magdi", "sami", "wafa"]);
        evening.Single(p => p.UserId == "magdi").RoleKeys.ShouldBe(["manager"]);
        (await OnDutyAsync()).ShouldNotContain("dina");
        await using var db = _world.Db();
        (await db.Shifts.SingleAsync(s => s.ShiftId == Morning, Ct)).Closed.ShouldBeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    [InlineData(2026)]
    public async Task TheDayDeliveredShuffledAndTwiceEndsWithTheEveningTeamOnDuty(int seed)
    {
        var events = TheDay();
        var random = new Random(seed);
        var order = events.Concat(events.Where((_, i) => i % 3 == 0)).OrderBy(_ => random.Next()).ToArray();
        foreach (var (type, data, at) in order) await DeliverAsync(type, data, at);
        Go(At(14, 20));

        (await OnDutyAsync()).ShouldBe(["magdi", "sami", "wafa"]);
        await using var db = _world.Db();
        (await db.Shifts.CountAsync(Ct)).ShouldBe(2);
        (await db.Shifts.SingleAsync(s => s.ShiftId == Morning, Ct)).Closed.ShouldBeTrue();
        (await db.Shifts.SingleAsync(s => s.ShiftId == Evening, Ct)).Closed.ShouldBeFalse();
    }

    [Fact]
    public async Task TheEveningDesksNextStoryGoesToWhoeverHasTheLeastOpenWork()
    {
        await LiveUntilAsync(At(14, 20));
        foreach (var (user, count) in new[] { ("sami", 2), ("wafa", 1) })
            for (var i = 0; i < count; i++)
                await DeliverAsync(WorkItemEvents.Assigned("content"), new WorkItemAssigned(
                    new WorkItemSnapshot(new WorkItemRef("content", "content", Guid.NewGuid().ToString("D")), "A story", "assigned",
                        WorkItemAssignee.User(user), null, null), null), At(14, 20));
        // Work still held by the morning (now gone home) does not make them look available.
        await DeliverAsync(WorkItemEvents.Assigned("content"), new WorkItemAssigned(
            new WorkItemSnapshot(new WorkItemRef("content", "content", Guid.NewGuid().ToString("D")), "A story", "assigned",
                WorkItemAssignee.User("dina"), null, null), null), At(14, 20));

        (await UnitAsync(Politics)).Value.People.Select(p => (p.UserId, p.OpenItems)).ShouldBe([("magdi", 0), ("wafa", 1), ("sami", 2)]);
    }

    [Fact]
    public async Task AnEveningThatNobodyEndsStopsCountingTwelveHoursAfterItsPlannedEnd()
    {
        await LiveUntilAsync(At(14, 20));
        Go(At(22).AddHours(_world.Options.StaleAttendanceHours).AddMinutes(-1));
        (await OnDutyAsync()).ShouldBe(["magdi", "sami", "wafa"]); // the Shifts clock is late: still counted

        Go(At(22).AddHours(_world.Options.StaleAttendanceHours).AddMinutes(1));
        (await OnDutyAsync()).ShouldBeEmpty();
    }
}
