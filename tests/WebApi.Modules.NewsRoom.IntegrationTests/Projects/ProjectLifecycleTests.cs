using Ardalis.Result;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.Content.Contracts;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using soft.square.net.WebApi.SharedKernel;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>The workflow's reports, the moderator's fix and kill, who reads what, and what other modules' events do.</summary>
public sealed class ProjectLifecycleTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheWorkflowMovesAProjectAndEachMoveIsPublishedOnce()
    {
        var project = await _world.ProjectAsync();

        (await _world.ReportAsync(project.Id, "inproduction")).Value.State.ShouldBe("InProduction");
        var events = (await _world.OutboxAsync()).Count;
        var repeated = await _world.ReportAsync(project.Id, "InProduction");

        repeated.IsSuccess.ShouldBeTrue();
        repeated.Value.State.ShouldBe("InProduction");
        (await _world.OutboxAsync()).Count.ShouldBe(events);

        (await _world.ReportAsync(project.Id, "ReadyForDesk")).IsSuccess.ShouldBeTrue();
        var changes = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectStateChanged))
            .Select(e => e.DataAs<ProjectStateChanged>()).OrderBy(c => c.Version).ToList();
        changes.Select(c => (c.PreviousState, c.State)).ShouldBe(
            [(null, "Approved"), ("Approved", "InProduction"), ("InProduction", "ReadyForDesk")]);
        changes[^1].ChangedBy.ShouldBe("elsa");
        (await _world.OutboxAsync(NewsRoomEventTypes.WorkItemStateChanged)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task BadReportsChangeNothing()
    {
        var project = await _world.ProjectAsync();

        (await _world.ReportAsync(project.Id, "Killed")).Status.ShouldBe(ResultStatus.Invalid);
        (await _world.ReportAsync(project.Id, "Approved")).Status.ShouldBe(ResultStatus.Invalid);
        (await _world.ReportAsync(project.Id, "4")).Status.ShouldBe(ResultStatus.Invalid);
        (await _world.ReportAsync(project.Id, "InProduction", approval: null)).Status.ShouldBe(ResultStatus.Invalid);
        (await _world.ReportAsync(project.Id, "NeedsModeration")).Status.ShouldBe(ResultStatus.Invalid);
        (await _world.ReportAsync(project.Id, "InProduction", approval: 2)).Status.ShouldBe(ResultStatus.Conflict);
        (await _world.ReportAsync(project.Id, "ReadyForDesk")).Status.ShouldBe(ResultStatus.Conflict);
        (await _world.ReportAsync(project.Id, "InProduction", user: "moderator")).Status.ShouldBe(ResultStatus.Forbidden);
        (await _world.ReportAsync(project.Id, "InProduction", user: "stranger")).Status.ShouldBe(ResultStatus.NotFound);
        (await _world.ReportAsync(Guid.NewGuid(), "InProduction")).Status.ShouldBe(ResultStatus.NotFound);

        (await _world.ReadAsync(project.Id)).Version.ShouldBe(project.Version);
    }

    [Fact]
    public async Task AfterNeedsModerationTheModeratorApprovesAgain()
    {
        var project = await _world.ProjectAsync();
        var waiting = (await _world.ReportAsync(project.Id, "NeedsModeration", reason: "No category of the Section")).Value;
        waiting.StateReason.ShouldBe("No category of the Section");

        var corrected = await _world.FixAsync(project.Id, waiting.Version, section: Sport, categories: ["sport"]);

        corrected.Value.State.ShouldBe("Approved");
        corrected.Value.ApprovalNumber.ShouldBe(2);
        corrected.Value.PostId.ShouldBe(project.PostId);
        _world.Content.CategoriesSet.ShouldHaveSingleItem().Categories.ShouldBe(["sport"]);
        var again = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectReapproved)).ShouldHaveSingleItem();
        again.DataAs<ProjectApproved>().ApprovalNumber.ShouldBe(2);
        again.UnitPath.ShouldBe(PathOf(Sport));
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).ShouldHaveSingleItem();

        // A late report about the first approval moves nothing.
        (await _world.ReportAsync(project.Id, "InProduction", approval: 1)).Status.ShouldBe(ResultStatus.Conflict);
        (await _world.ReportAsync(project.Id, "InProduction", approval: 2)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(403, ResultStatus.Forbidden)]
    [InlineData(409, ResultStatus.Conflict)]
    public async Task WhenContentRefusesTheCategoriesTheProjectStaysAsItWas(int status, ResultStatus expected)
    {
        var project = await _world.ProjectAsync();
        var waiting = (await _world.ReportAsync(project.Id, "NeedsModeration", reason: "Wrong")).Value;
        _world.Content.CategoryRefusal = status;

        (await _world.FixAsync(project.Id, waiting.Version, categories: ["sport"])).Status.ShouldBe(expected);

        var stored = await _world.ReadAsync(project.Id);
        stored.Version.ShouldBe(waiting.Version);
        stored.Categories.ShouldBe(["politics"]);
    }

    [Fact]
    public async Task AFixIsRefusedInProductionAndWithAnOldVersion()
    {
        var project = await _world.ProjectAsync();
        var producing = (await _world.ReportAsync(project.Id, "InProduction")).Value;

        (await _world.FixAsync(project.Id, producing.Version, categories: ["sport"])).Status.ShouldBe(ResultStatus.Conflict);
        (await _world.FixAsync(project.Id, project.Version, categories: ["sport"])).Status.ShouldBe(ResultStatus.Conflict);
        _world.Content.CategoriesSet.ShouldBeEmpty();
    }

    [Fact]
    public async Task AModeratorKillsAProjectAndTheWorkflowCannotMoveIt()
    {
        var project = await _world.ProjectAsync();
        (await _world.KillAsync(project.Id, project.Version, reason: null)).Status.ShouldBe(ResultStatus.Invalid);

        var killed = await _world.KillAsync(project.Id, project.Version);

        killed.Value.State.ShouldBe("Killed");
        (await _world.ReportAsync(project.Id, "InProduction")).Status.ShouldBe(ResultStatus.Conflict);
        // A broken domain rule: the route group answers it with 409.
        await Should.ThrowAsync<DomainException>(() => _world.KillAsync(project.Id, killed.Value.Version));
    }

    [Fact]
    public async Task ProjectsAreListedAndReadOnlyByThoseTheyConcern()
    {
        var result = await _world.ApproveAsync(await _world.SubmittedAsync(), Line(Politics), Line(Sport, "sport"));
        var politics = result.Value.Projects[0];
        var sport = result.Value.Projects[1];
        _world.Grant("follower", NewsRoomPermissions.Projects, $"unit:{Sport:N}");

        async Task<Guid[]> ListAs(string user, ListProjectsQuery? query = null)
        {
            _world.User = user;
            var page = await _world.RequestAsync(r => new ListProjectsHandler(r.Projects, r.Access, r.Views,
                Microsoft.Extensions.Options.Options.Create(_world.Options)).Handle(query ?? new ListProjectsQuery(), Ct));
            page.Value.Total.ShouldBe(page.Value.Items.Count);
            return [.. page.Value.Items.Select(p => p.Id).Order()];
        }

        Guid[] both = [.. new[] { politics.Id, sport.Id }.Order()];
        (await ListAs("moderator")).ShouldBe(both);
        (await ListAs("elsa")).ShouldBe(both);
        (await ListAs("author")).ShouldBe(both);
        (await ListAs("follower")).ShouldBe([sport.Id]);
        _world.User = "moderator";
        var second = await _world.RequestAsync(r => new ListProjectsHandler(r.Projects, r.Access, r.Views,
            Microsoft.Extensions.Options.Options.Create(_world.Options)).Handle(new ListProjectsQuery(Page: 2, PageSize: 1), Ct));
        second.Value.Items.Count.ShouldBe(1);
        second.Value.Total.ShouldBe(2);
        (await ListAs("stranger")).ShouldBeEmpty();
        (await ListAs("elsa", new ListProjectsQuery(PostId: sport.PostId))).ShouldBe([sport.Id]);
        (await ListAs("elsa", new ListProjectsQuery(UnitId: Politics))).ShouldBe([politics.Id]);
        (await ListAs("elsa", new ListProjectsQuery(State: "approved", ProposalId: politics.ProposalId))).ShouldBe(both);
        (await ListAs("elsa", new ListProjectsQuery(State: "Killed"))).ShouldBeEmpty();

        async Task<(ResultStatus Project, ResultStatus Proposal)> ReadAs(string user, Guid id)
        {
            _world.User = user;
            var one = await _world.RequestAsync(r => new GetProjectHandler(r.Projects, r.Access, r.Views).Handle(new GetProjectQuery(id), Ct));
            var from = await _world.RequestAsync(r => new GetProjectProposalHandler(r.Projects, r.Proposals, r.Access)
                .Handle(new GetProjectProposalQuery(id), Ct));
            return (one.Status, from.Status);
        }

        (await ReadAs("elsa", politics.Id)).ShouldBe((ResultStatus.Ok, ResultStatus.Ok));
        (await ReadAs("follower", sport.Id)).ShouldBe((ResultStatus.Ok, ResultStatus.Ok));
        (await ReadAs("follower", politics.Id)).ShouldBe((ResultStatus.NotFound, ResultStatus.NotFound));
        (await ReadAs("stranger", sport.Id)).ShouldBe((ResultStatus.NotFound, ResultStatus.NotFound));

        // A follower reads, but does not moderate.
        _world.User = "follower";
        (await _world.KillAsync(sport.Id, sport.Version)).Status.ShouldBe(ResultStatus.Forbidden);
    }

    private Task PostStateAsync(int postId, string state, int version) =>
        _world.DeliverAsync(
            r => new PostStateChangedHandler(r, _world.Clock, NullLogger<PostStateChangedHandler>.Instance),
            ContentEventTypes.PostStateChanged,
            new { feedType = "post", postId, version, postState = state, by = "desk", at = Start });

    private Task PostUnpublishedAsync(int postId, int version) =>
        _world.DeliverAsync(
            r => new PostUnpublishedHandler(r, _world.Clock, NullLogger<PostUnpublishedHandler>.Instance),
            ContentEventTypes.PostUnpublished,
            new
            {
                postId, publicId = "p", version, reason = "takedown", postKind = "post.news", pressId = "press",
                primaryCategoryId = "politics", categories = new[] { "politics" }, publicPath = "/news/p",
                addresses = Array.Empty<object>(), languages = Array.Empty<string>(), ownerId = "author",
                writerIds = Array.Empty<string>(), at = Start, by = "desk"
            });

    [Fact]
    public async Task ATakeDownReachesThePublishedProjectOnce()
    {
        var project = await _world.ProjectAsync();
        await PostStateAsync(project.PostId!.Value, "Published", 6);

        await PostStateAsync(project.PostId!.Value, "AwaitingDeskReapproval", 7);
        (await _world.ReadAsync(project.Id)).State.ShouldBe("Published");
        await PostUnpublishedAsync(project.PostId!.Value, 7);
        await PostUnpublishedAsync(project.PostId!.Value, 7); // delivered again
        await PostUnpublishedAsync(9999, 1);                  // not a project's post

        (await _world.ReadAsync(project.Id)).State.ShouldBe("ReadyForDesk");
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectStateChanged))
            .Select(e => e.DataAs<ProjectStateChanged>())
            .Count(c => c.PreviousState == "Published" && c.State == "ReadyForDesk").ShouldBe(1);
    }

    [Fact]
    public async Task ContentsPublicationReachesTheProjectAndIsPublishedOn()
    {
        var project = await _world.ProjectAsync();

        await PostStateAsync(project.PostId!.Value, "Published", 6);
        await PostStateAsync(project.PostId!.Value, "Published", 6); // delivered again
        await PostStateAsync(9999, "Published", 1);                  // not a project's post

        (await _world.ReadAsync(project.Id)).State.ShouldBe("Published");
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectStateChanged))
            .Count(e => e.DataAs<ProjectStateChanged>().State == "Published").ShouldBe(1);
        // The workflow reporting it too is a no-op.
        (await _world.ReportAsync(project.Id, "Published")).IsSuccess.ShouldBeTrue();
    }

    /// <summary>Scheduled by hand before any workflow of the project reported: it must not stay open for work.</summary>
    [Fact]
    public async Task APostScheduledBeforeTheWorkflowReportsKeepsTheProjectScheduled()
    {
        var project = await _world.ProjectAsync();

        await PostStateAsync(project.PostId!.Value, "Submitted", 2);
        await PostStateAsync(project.PostId!.Value, "Scheduled", 6);

        (await _world.ReadAsync(project.Id)).State.ShouldBe("Scheduled");
        // The workflow that starts now, or read the project before the news came, cannot reopen it.
        (await _world.ReportAsync(project.Id, "InProduction")).Status.ShouldBe(ResultStatus.Conflict);
        (await _world.ReportAsync(project.Id, "ReadyForDesk")).Status.ShouldBe(ResultStatus.Conflict);
        // Its report of the schedule is a no-op.
        (await _world.ReportAsync(project.Id, "Scheduled")).IsSuccess.ShouldBeTrue();
        (await _world.ReadAsync(project.Id)).State.ShouldBe("Scheduled");
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectStateChanged))
            .Select(e => e.DataAs<ProjectStateChanged>()).OrderBy(c => c.Version).Select(c => (c.PreviousState, c.State))
            .ShouldBe([(null, "Approved"), ("Approved", "Scheduled")]);

        await PostStateAsync(project.PostId!.Value, "Published", 7);
        (await _world.ReadAsync(project.Id)).State.ShouldBe("Published");
    }

    [Fact]
    public async Task AModeratorsFixOfAPostThatIsStillScheduledDoesNotReopenTheProject()
    {
        var project = await _world.ProjectAsync();
        (await _world.ReportAsync(project.Id, "NeedsModeration", reason: "No category of the Section")).IsSuccess.ShouldBeTrue();
        await PostStateAsync(project.PostId!.Value, "Scheduled", 6);
        var waiting = await _world.ReadAsync(project.Id);
        waiting.State.ShouldBe("NeedsModeration");

        var corrected = await _world.FixAsync(project.Id, waiting.Version, section: Sport, categories: ["sport"]);

        corrected.Value.State.ShouldBe("Scheduled");
        corrected.Value.ApprovalNumber.ShouldBe(2);
        // The workflow still hears of the new approval.
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectReapproved)).ShouldHaveSingleItem();
        (await _world.ReportAsync(project.Id, "InProduction", approval: 2)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Theory]
    [InlineData("Approved", "ReadyForDesk")]
    [InlineData("AwaitingDeskReapproval", "ReadyForDesk")]
    [InlineData("Returned", "InProduction")]
    public async Task APostTakenOffTheScheduleMovesItsProjectOn(string postState, string expected)
    {
        var project = await _world.ProjectAsync();
        (await _world.ReportAsync(project.Id, "InProduction")).IsSuccess.ShouldBeTrue();
        await PostStateAsync(project.PostId!.Value, "Scheduled", 6);

        await PostStateAsync(project.PostId!.Value, postState, 7);

        (await _world.ReadAsync(project.Id)).State.ShouldBe(expected);
    }

    [Fact]
    public async Task AScheduleHeardOfAfterItWasTakenBackIsIgnored()
    {
        var project = await _world.ProjectAsync();
        (await _world.ReportAsync(project.Id, "InProduction")).IsSuccess.ShouldBeTrue();

        await PostStateAsync(project.PostId!.Value, "Approved", 7); // unscheduled again
        await PostStateAsync(project.PostId!.Value, "Scheduled", 6);

        (await _world.ReadAsync(project.Id)).State.ShouldBe("InProduction");
    }

    [Fact]
    public async Task ContentsCategoryChangeIsMirroredWithoutAStateChange()
    {
        var project = await _world.ProjectAsync();
        var events = (await _world.OutboxAsync()).Count;

        await _world.DeliverAsync(r => new PostCategoriesChangedHandler(r, _world.Clock), ContentEventTypes.PostCategoriesChanged,
            new
            {
                postId = project.PostId, publicId = project.PostPublicId, version = 3, pressId = "daily",
                primaryCategoryId = "sport", categories = new[] { "economy", "sport" }, previousCategories = new[] { "politics" }
            });

        var stored = await _world.ReadAsync(project.Id);
        stored.Categories.ShouldBe(["sport", "economy"]);
        stored.State.ShouldBe("Approved");
        // No state changed, so the only event says what the project is now.
        var published = await _world.OutboxAsync();
        published.Count.ShouldBe(events + 1);
        var details = published.Single(e => e.Type == NewsRoomEventTypes.ProjectDetailsChanged).DataAs<ProjectDetailsChanged>();
        details.Categories.ShouldBe(["sport", "economy"]);
        details.State.ShouldBe("Approved");
    }

    [Fact]
    public async Task AUnitMoveRebasesTheProjects()
    {
        var project = await _world.ProjectAsync();
        var moved = $"/11111111111111111111111111111111/{Politics:N}";

        await using (var db = _world.Db())
        {
            var envelope = new Contracts.Messaging.IntegrationEnvelope(Guid.NewGuid(), OrgEvents.UnitMoved, "acme", "unit", Start, "c",
                "organization", System.Text.Json.JsonSerializer.SerializeToElement(
                    new UnitMoved(Politics, Department, Department, Guid.Parse("11111111-1111-1111-1111-111111111111"),
                        PathOf(Politics), moved, 2), Contracts.Messaging.IntegrationEnvelope.JsonOptions));
            await new UnitMovedHandler(new EfRepository<Proposal>(db),
                    new EfRepository<Core.PostProjectAggregate.PostProject>(db),
                    new EfRepository<Core.BindingAggregate.WorkflowBinding>(db), new Infrastructure.Data.WorkloadStore(db),
                    new UseCases.Bindings.BindingAnnouncer(Testing.NewsRoomContexts.EventsFor(db)), NullLogger<UnitMovedHandler>.Instance)
                .HandleAsync(envelope, Ct);
            await db.SaveChangesAsync(Ct);
        }

        var stored = await _world.ReadAsync(project.Id);
        stored.SectionPath.ShouldBe(moved);
        stored.ProposalUnitPath.ShouldBe(DepartmentPath);
        stored.Version.ShouldBe(project.Version);
    }
}
