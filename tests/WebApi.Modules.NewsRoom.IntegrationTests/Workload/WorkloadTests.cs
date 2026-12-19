using System.Text.Json;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.Content.Contracts;
using soft.square.net.Shifts.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Workload;

/// <summary>
/// The workload read model over the module's real data access: events are delivered as the platform's inbox does it (one
/// save per event, by the inbox, not the handler), also late, twice and in every order.
/// </summary>
public sealed class WorkloadTests : IDisposable
{
    private readonly ProjectScenario _world = new();
    private readonly TestCatalog _catalog = TestCatalog.AsOnMain();

    public WorkloadTests()
    {
        _world.Grant("chief", NewsRoomPermissions.Manage);
        _world.Clock.Advance(TimeSpan.FromHours(1)); // 10:00, in the middle of the shift
    }

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset At(int hour, int minute = 0) => new(2026, 11, 28, hour, minute, 0, TimeSpan.Zero);

    private static ShiftMemberSnapshot Member(string user, string role, DateTimeOffset? inAt = null, DateTimeOffset? outAt = null) =>
        new(user, role, false, inAt, outAt, null, "expected");

    private static ShiftSnapshot Shift(int id, Guid unit, params ShiftMemberSnapshot[] members) =>
        new(id, unit, PathOf(unit), null, At(9), At(17), true, null, null, members);

    private async Task DeliverAsync(string type, object data, DateTimeOffset at, string subject = "x", string? unitPath = null)
    {
        await using var db = _world.Db();
        var envelope = new IntegrationEnvelope(Guid.NewGuid(), type, "acme", subject, at, "c", type.Split('.')[0],
            JsonSerializer.SerializeToElement(data, data.GetType(), IntegrationEnvelope.JsonOptions), UnitPath: unitPath);
        var projector = new WorkloadProjector(new Infrastructure.Data.WorkloadStore(db));
        IIntegrationEventHandler handler =
            type.StartsWith("shifts.", StringComparison.Ordinal) ? new ShiftEventsHandler(projector)
            : WorkItemEvents.IsAssigned(type) ? new WorkItemAssignedHandler(projector)
            : WorkItemEvents.IsStateChanged(type) ? new WorkItemStateHandler(projector)
            : WorkItemEvents.IsRemoved(type) ? new WorkItemRemovedHandler(projector)
            : new ContentRemovedHandler(projector);
        await handler.HandleAsync(envelope, Ct);
        await db.SaveChangesAsync(Ct);
    }

    private static WorkItemSnapshot Content(Guid id, string state, string? user) =>
        new(new WorkItemRef("content", "content", id.ToString("D")), "A content", state,
            user is null ? null : WorkItemAssignee.User(user), null, null);

    private Task AssignedAsync(Guid id, string state, string? user, DateTimeOffset at) =>
        DeliverAsync(WorkItemEvents.Assigned("content"), new WorkItemAssigned(Content(id, state, user), null), at);

    private Task StateAsync(Guid id, string state, string? user, DateTimeOffset at) =>
        DeliverAsync(WorkItemEvents.StateChanged("content"), new WorkItemStateChanged(Content(id, state, user), "x"), at);

    private Task DeletedAsync(Guid id, DateTimeOffset at, string type = ContentEventTypes.ContentDeleted) =>
        DeliverAsync(type, new ContentFeedEvent("content.deleted", null, id, 9, null, null, null, "x", at, null), at);

    private async Task<int[]> CountsAsync(params string[] users)
    {
        _world.User = "elsa";
        var result = await _world.RequestAsync(r => new QueryWorkloadHandler(r.Workload, _catalog.Source(_world.Options))
            .Handle(new QueryWorkloadQuery(users), Ct));
        result.Value.Items.Select(i => i.UserId).ShouldBe(users.Distinct());
        return [.. result.Value.Items.Select(i => i.OpenItems)];
    }

    private async Task<Result<UnitWorkload>> UnitAsync(Guid unit, string user = "elsa")
    {
        _world.User = user;
        return await _world.RequestAsync(r => new GetUnitWorkloadHandler(r.Workload, r.ProposalAccess, _world.Units,
                Microsoft.Extensions.Options.Options.Create(_world.Options), _catalog.Source(_world.Options), _world.Clock,
                NullLogger<GetUnitWorkloadHandler>.Instance)
            .Handle(new GetUnitWorkloadQuery(unit), Ct));
    }

    private async Task<string[]> PresentAsync(Guid unit) => [.. (await UnitAsync(unit)).Value.People.Select(p => p.UserId).Order()];

    [Fact]
    public async Task OpenItemsAreThoseAssignedToAPersonAndNotClosedOrRemoved()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        await AssignedAsync(a, "assigned", "amal", At(9));
        await AssignedAsync(b, "assigned", "amal", At(9));
        await AssignedAsync(c, "in-review", "amal", At(9));
        await AssignedAsync(d, "assigned", "basil", At(9));
        (await CountsAsync("amal", "basil", "nobody", "amal")).ShouldBe([3, 1, 0]);

        await StateAsync(a, "accepted", "amal", At(10));
        await AssignedAsync(b, "assigned", "basil", At(10));
        (await CountsAsync("amal", "basil")).ShouldBe([1, 2]);

        await DeletedAsync(c, At(11));
        await DeletedAsync(d, At(11), ContentEventTypes.ContentArchived);
        (await CountsAsync("amal", "basil")).ShouldBe([0, 1]);

        // Late and repeated deliveries bring nothing back.
        await AssignedAsync(a, "assigned", "amal", At(9));
        await AssignedAsync(c, "in-review", "amal", At(9));
        await AssignedAsync(b, "assigned", "amal", At(9));
        await AssignedAsync(b, "assigned", "basil", At(10));
        (await CountsAsync("amal", "basil")).ShouldBe([0, 1]);
        // A removal that arrives before anything else about the item still wins over older news of it.
        var late = Guid.NewGuid();
        await DeletedAsync(late, At(11));
        await AssignedAsync(late, "assigned", "amal", At(10));
        (await CountsAsync("amal")).ShouldBe([0]);

        await using var db = _world.Db();
        (await db.WorkItems.CountAsync(Ct)).ShouldBe(5);
    }

    [Fact]
    public async Task OtherModulesItemsCountWhileUnitsAndFinishedProjectsDoNot()
    {
        await DeliverAsync(WorkItemEvents.Assigned("desk"), new WorkItemAssigned(
            new WorkItemSnapshot(new WorkItemRef("desk", "task", "7"), "A task", "Open", WorkItemAssignee.User("amal"), null, null), null), At(9));
        await DeliverAsync(WorkItemEvents.Assigned("newsroom"), new WorkItemAssigned(
            new WorkItemSnapshot(new WorkItemRef("newsroom", "project", "p"), "A project", "Approved",
                WorkItemAssignee.Unit("amal"), null, null), null), At(9));

        (await CountsAsync("amal")).ShouldBe([1]);
        _world.Options.ClosedWorkItemStates = "desk:Open";
        (await CountsAsync("amal")).ShouldBe([0]);
        (await Task.FromResult(new NewsRoomOptions().ClosedStateKeys()))
            .ShouldBe(["content:accepted", "newsroom:Published", "newsroom:Killed"]);
    }

    private Task ItemAsync(string module, string type, string id, string state, string user, DateTimeOffset at) =>
        DeliverAsync(WorkItemEvents.Assigned(module), new WorkItemAssigned(
            new WorkItemSnapshot(new WorkItemRef(module, type, id), "An item", state, WorkItemAssignee.User(user), null, null), null), at);

    private Task RemovedAsync(string module, string type, string id, DateTimeOffset at) =>
        DeliverAsync(WorkItemEvents.Removed(module), new WorkItemRemoved(new WorkItemRef(module, type, id)) { Reason = "unassigned" }, at);

    [Fact]
    public async Task WhatEachModuleDeclaresClosedIsNoLongerOpenWork()
    {
        // Finished work of modules the setting does not name: answered and cancelled decisions, a closed problem,
        // a done reminder, a dismissed withdrawal.
        await ItemAsync("elsa", "decision", "d1", "answered", "amal", At(9));
        await ItemAsync("elsa", "decision", "d2", "cancelled", "amal", At(9));
        await ItemAsync("elsa", "workflow-problem", "p1", "closed", "amal", At(9));
        await ItemAsync("media", "rights-expired", "m1", "Done", "amal", At(9));
        await ItemAsync("content", "asset-withdrawn", "w1", "dismissed", "amal", At(9));
        // Their open ones still count.
        await ItemAsync("elsa", "decision", "d3", "open", "amal", At(9));
        await ItemAsync("content", "asset-withdrawn", "w2", "open", "amal", At(9));

        (await CountsAsync("amal")).ShouldBe([2]);

        // A state is closed only for the type that declares it: "closed" of another Elsa type is still open work.
        await ItemAsync("elsa", "other", "o1", "closed", "amal", At(9));
        (await CountsAsync("amal")).ShouldBe([3]);
    }

    [Fact]
    public async Task APostReviewCountsForItsReviewerUntilItLeavesReview()
    {
        // Content's content:post-review:{postId} (its "in-review" is open; done, returned and handed-back are closed).
        _catalog.Declare("content", "post-review", "done", "returned", "handed-back");
        await ItemAsync("content", "post-review", "12", "in-review", "amal", At(9));
        await ItemAsync("content", "post-review", "13", "in-review", "amal", At(9));
        (await CountsAsync("amal")).ShouldBe([2]);

        // Returned to the author: closed, still under the reviewer who had it.
        await DeliverAsync(WorkItemEvents.StateChanged("content"), new WorkItemStateChanged(
            new WorkItemSnapshot(new WorkItemRef("content", "post-review", "12"), "A post", "returned", WorkItemAssignee.User("amal"), null,
                null), "in-review"), At(10));
        (await CountsAsync("amal")).ShouldBe([1]);

        // Reviewed again later: the same item, assigned again, counts again.
        await ItemAsync("content", "post-review", "12", "in-review", "amal", At(11));
        (await CountsAsync("amal")).ShouldBe([2]);
    }

    [Fact]
    public async Task ANoticeIsNoOnesWork()
    {
        // Impersonation's "someone acted as you": My Work lists it until it is read, but it takes no work.
        await ItemAsync("impersonation", "notice", "n1", "Unread", "amal", At(9));
        await ItemAsync("impersonation", "notice", "n2", "Unread", "amal", At(9));
        await ItemAsync("elsa", "decision", "d1", "open", "amal", At(9));
        (await CountsAsync("amal")).ShouldBe([1]);

        // Also without the catalog.
        _catalog.Missing = true;
        (await CountsAsync("amal")).ShouldBe([1]);
        _catalog.Missing = false;

        // Only the named type: another Impersonation type still counts. An empty setting counts every type.
        await ItemAsync("impersonation", "other", "x1", "Unread", "amal", At(9));
        (await CountsAsync("amal")).ShouldBe([2]);
        _world.Options.NotWorkItemTypes = "";
        (await CountsAsync("amal")).ShouldBe([4]);
        _world.Options.NotWorkItemTypes = " impersonation : other , bad, :x";
        (await CountsAsync("amal")).ShouldBe([3]);
    }

    [Fact]
    public async Task WithoutTheCatalogOnlyTheSettingClosesItems()
    {
        await ItemAsync("elsa", "decision", "d1", "answered", "amal", At(9));
        await AssignedAsync(Guid.NewGuid(), "accepted", "amal", At(9));

        _catalog.Missing = true;
        (await CountsAsync("amal")).ShouldBe([1]);
        _catalog.Missing = false;
        _catalog.Down = true;
        (await CountsAsync("amal")).ShouldBe([1]);
        _catalog.Down = false;
        (await CountsAsync("amal")).ShouldBe([0]);
        // The setting still adds states a module does not declare (a tenant pipeline's own final stage).
        await AssignedAsync(Guid.NewGuid(), "published-elsewhere", "amal", At(9));
        (await CountsAsync("amal")).ShouldBe([1]);
        _world.Options.ClosedWorkItemStates = NewsRoomOptions.DefaultClosedWorkItemStates + ",content:published-elsewhere";
        (await CountsAsync("amal")).ShouldBe([0]);
    }

    [Fact]
    public async Task ARemovedItemIsNobodysWorkUntilItIsAssignedAgain()
    {
        await ItemAsync("elsa", "workflow-problem", "p1", "open", "amal", At(9));
        await ItemAsync("elsa", "decision", "d1", "open", "amal", At(9));
        (await CountsAsync("amal")).ShouldBe([2]);

        await RemovedAsync("elsa", "workflow-problem", "p1", At(10));
        (await CountsAsync("amal")).ShouldBe([1]);

        // Older news of it changes nothing; a newer assignment brings it back.
        await ItemAsync("elsa", "workflow-problem", "p1", "open", "amal", At(9, 30));
        (await CountsAsync("amal")).ShouldBe([1]);
        await ItemAsync("elsa", "workflow-problem", "p1", "open", "basil", At(11));
        (await CountsAsync("amal", "basil")).ShouldBe([1, 1]);
    }

    private (string Type, object Data, DateTimeOffset At)[] AShift() =>
    [
        (ShiftsEvents.Published, new ShiftPublished(Shift(1, Politics, Member("amal", "writer"), Member("basil", "editor"))), At(8)),
        (ShiftsEvents.CheckedIn, new ShiftCheckedIn(1, Politics, "amal", ["writer"], At(9), "amal", "present"), At(9)),
        (ShiftsEvents.CheckedIn, new ShiftCheckedIn(1, Politics, "basil", ["editor"], At(9, 5), "basil", "present"), At(9, 5)),
        (ShiftsEvents.CheckedOut, new ShiftCheckedOut(1, Politics, "amal", At(9, 30), "amal", false, "left-early"), At(9, 30))
    ];

    public static TheoryData<int, int, int, int> EveryOrder()
    {
        var data = new TheoryData<int, int, int, int>();
        for (var a = 0; a < 4; a++)
            for (var b = 0; b < 4; b++)
                for (var c = 0; c < 4; c++)
                    for (var d = 0; d < 4; d++)
                        if (new[] { a, b, c, d }.Distinct().Count() == 4)
                            data.Add(a, b, c, d);
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryOrder))]
    public async Task AttendanceComesOutTheSameInEveryDeliveryOrder(int first, int second, int third, int fourth)
    {
        var events = AShift();
        foreach (var index in new[] { first, second, third, fourth, first })
            await DeliverAsync(events[index].Type, events[index].Data, events[index].At);

        var people = (await UnitAsync(Politics)).Value.People;

        var basil = people.ShouldHaveSingleItem();
        basil.UserId.ShouldBe("basil");
        basil.RoleKeys.ShouldBe(["editor"]);
        basil.ShiftIds.ShouldBe([1]);
        basil.CheckedInAt.ShouldBe(At(9, 5));
    }

    [Fact]
    public async Task ACheckInIsEnoughAndTheLaterSnapshotFillsInTheShift()
    {
        await DeliverAsync(ShiftsEvents.CheckedIn, new ShiftCheckedIn(2, Politics, "amal", ["writer"], At(9), "amal", "present"), At(9));
        (await PresentAsync(Politics)).ShouldBe(["amal"]);
        (await PresentAsync(Sport)).ShouldBeEmpty();

        // The shift belongs to Sport now: the snapshot is the picture that counts.
        await DeliverAsync(ShiftsEvents.Updated, new ShiftUpdated(Shift(2, Sport, Member("amal", "lead", At(9)))), At(9, 30));
        (await PresentAsync(Politics)).ShouldBeEmpty();
        (await UnitAsync(Sport)).Value.People.ShouldHaveSingleItem().RoleKeys.ShouldBe(["lead"]);
    }

    [Fact]
    public async Task SomeoneTakenOffTheRotaIsNoLongerIn()
    {
        await DeliverAsync(ShiftsEvents.CheckedIn, new ShiftCheckedIn(3, Politics, "amal", ["writer"], At(9), "amal", "present"), At(9));
        await DeliverAsync(ShiftsEvents.Updated, new ShiftUpdated(Shift(3, Politics, Member("basil", "editor", At(9, 10)))), At(9, 30));
        (await PresentAsync(Politics)).ShouldBe(["basil"]);

        // A check-in older than that picture, of someone it does not know, is not believed.
        await DeliverAsync(ShiftsEvents.CheckedIn, new ShiftCheckedIn(3, Politics, "dina", ["writer"], At(9, 1), "dina", "present"),
            At(9, 1));
        // One made after it is.
        await DeliverAsync(ShiftsEvents.CheckedIn, new ShiftCheckedIn(3, Politics, "amal", ["writer"], At(9, 40), "amal", "present"),
            At(9, 40));
        (await PresentAsync(Politics)).ShouldBe(["amal", "basil"]);
        // An older picture arriving late takes nobody out.
        await DeliverAsync(ShiftsEvents.Published, new ShiftPublished(Shift(3, Politics)), At(8));
        (await PresentAsync(Politics)).ShouldBe(["amal", "basil"]);
    }

    [Theory]
    [InlineData(ShiftsEvents.Ended)]
    [InlineData(ShiftsEvents.Cancelled)]
    public async Task AnEndedOrCancelledShiftStaysClosedWhateverArrivesLate(string type)
    {
        var shift = Shift(4, Politics, Member("amal", "writer", At(9)));
        object over = type == ShiftsEvents.Ended
            ? new ShiftEnded(shift with { EndedAt = At(9, 45) }, "shifts:clock", At(9, 45))
            : new ShiftCancelled(shift, "boss", At(9, 45));
        await DeliverAsync(type, over, At(9, 45));

        await DeliverAsync(ShiftsEvents.CheckedIn, new ShiftCheckedIn(4, Politics, "amal", ["writer"], At(9), "amal", "present"), At(9));
        await DeliverAsync(ShiftsEvents.Updated, new ShiftUpdated(shift), At(9, 50));

        (await PresentAsync(Politics)).ShouldBeEmpty();
    }

    [Fact]
    public async Task AShiftThatNeverEndedStopsCountingAndTheLeastLoadedComeFirst()
    {
        await DeliverAsync(ShiftsEvents.Published, new ShiftPublished(
            Shift(5, Politics, Member("amal", "writer", At(9)), Member("basil", "writer", At(9)))), At(9));
        await AssignedAsync(Guid.NewGuid(), "assigned", "amal", At(9));

        var people = (await UnitAsync(Politics)).Value.People;
        people.Select(p => (p.UserId, p.OpenItems)).ShouldBe([("basil", 0), ("amal", 1)]);

        _world.Clock.Advance(TimeSpan.FromHours(20)); // 06:00 next day: 13 hours after the planned end
        (await UnitAsync(Politics)).Value.People.ShouldBeEmpty();
    }

    [Fact]
    public async Task AUnitsWorkloadIsReadWithAPermissionOnIt()
    {
        _world.Grant("desk", NewsRoomPermissions.Moderate, $"unit:{Sport:N}");

        (await UnitAsync(Sport, "desk")).IsSuccess.ShouldBeTrue();
        (await UnitAsync(Politics, "desk")).Status.ShouldBe(ResultStatus.Forbidden);
        (await UnitAsync(Guid.NewGuid())).Status.ShouldBe(ResultStatus.Invalid);
        (await _world.RequestAsync(r => new QueryWorkloadHandler(r.Workload, _catalog.Source(_world.Options))
            .Handle(new QueryWorkloadQuery([]), Ct)))
            .Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task AMovedSectionAndAMovedUnitKeepTheShiftsPlace()
    {
        var legacy = new ShiftSnapshot(6, null, null, 12, At(9), At(17), true, null, null, [Member("amal", "writer", At(9))]);
        await DeliverAsync(ShiftsEvents.Published, new ShiftPublished(legacy), At(9));
        (await PresentAsync(Politics)).ShouldBeEmpty();

        await DeliverAsync(ShiftsEvents.SectionMoved, new SectionMoved(12, Politics), At(9, 30), unitPath: PathOf(Politics));

        (await PresentAsync(Politics)).ShouldBe(["amal"]);
        await using var db = _world.Db();
        (await db.Shifts.SingleAsync(Ct)).UnitPath.ShouldBe(PathOf(Politics));
    }

    private sealed class Sources : IShiftsSource, IContentAssignments
    {
        public List<ShiftSnapshot> Shifts { get; } = [];
        public Dictionary<string, AssignedContents> Contents { get; } = [];
        public bool Down { get; set; }

        public Task<IReadOnlyList<ShiftSnapshot>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ShiftSnapshot>>(Shifts);

        public Task<AssignedContents> OfUserAsync(string userId, CancellationToken ct) =>
            Down ? throw new SourceUnavailableException("Content answered 403")
                : Task.FromResult(Contents.GetValueOrDefault(userId) ?? new AssignedContents([], true));
    }

    private async Task<Result<ReconcileReport>> ReconcileAsync(Sources sources, bool prune, string user = "chief")
    {
        _world.User = user;
        return await _world.RequestAsync(r => new ReconcileWorkloadHandler(r.Workload, new WorkloadProjector(r.Workload), sources,
                sources, r.ProposalAccess, _world.Clock, NullLogger<ReconcileWorkloadHandler>.Instance)
            .Handle(new ReconcileWorkloadCommand(prune), Ct));
    }

    [Fact]
    public async Task ReconcilingBringsInWhatWasMissedAndRemovesOnlyWhenAsked()
    {
        Guid kept = Guid.NewGuid(), gone = Guid.NewGuid(), moved = Guid.NewGuid(), unseen = Guid.NewGuid();
        await AssignedAsync(kept, "assigned", "amal", At(9));
        await AssignedAsync(gone, "assigned", "amal", At(9));
        await AssignedAsync(moved, "assigned", "amal", At(9));
        await DeliverAsync(ShiftsEvents.Published, new ShiftPublished(Shift(7, Politics, Member("amal", "writer", At(9)))), At(9));
        var sources = new Sources();
        sources.Shifts.Add(Shift(8, Sport, Member("basil", "editor", At(9, 30))) with { UnitPath = null });
        sources.Contents["amal"] = new([new(kept, "assigned")], true);
        sources.Contents["basil"] = new([new(moved, "in-progress"), new(unseen, "assigned")], true);

        var added = (await ReconcileAsync(sources, prune: false)).Value;

        added.ShouldBe(new ReconcileReport(1, 0, 2, 3, 0, 0));
        (await CountsAsync("amal", "basil")).ShouldBe([2, 2]);
        (await PresentAsync(Politics)).ShouldBe(["amal"]);
        (await PresentAsync(Sport)).ShouldBe(["basil"]);

        _world.Clock.Advance(TimeSpan.FromMinutes(1));
        var pruned = (await ReconcileAsync(sources, prune: true)).Value;

        pruned.ContentsRemoved.ShouldBe(1);
        pruned.ShiftsClosed.ShouldBe(1);
        (await CountsAsync("amal", "basil")).ShouldBe([1, 2]);
        (await PresentAsync(Politics)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ReconcilingNeverPrunesAPersonWhoseListWasCutShort()
    {
        await AssignedAsync(Guid.NewGuid(), "assigned", "amal", At(9));
        var sources = new Sources();
        sources.Contents["amal"] = new([], false);

        var report = (await ReconcileAsync(sources, prune: true)).Value;

        report.ContentsRemoved.ShouldBe(0);
        report.UsersTruncated.ShouldBe(1);
        (await CountsAsync("amal")).ShouldBe([1]);
    }

    [Fact]
    public async Task ReconcilingNeedsATenantWideManagerAndChangesNothingWhenASourceIsDown()
    {
        await AssignedAsync(Guid.NewGuid(), "assigned", "amal", At(9));
        var sources = new Sources { Down = true };
        sources.Shifts.Add(Shift(9, Politics, Member("amal", "writer", At(9))));

        (await ReconcileAsync(sources, false, "elsa")).Status.ShouldBe(ResultStatus.Forbidden);
        (await ReconcileAsync(sources, true)).Status.ShouldBe(ResultStatus.Unavailable);

        (await CountsAsync("amal")).ShouldBe([1]);
        await using var db = _world.Db();
        (await db.Shifts.CountAsync(Ct)).ShouldBe(0);
    }
}
