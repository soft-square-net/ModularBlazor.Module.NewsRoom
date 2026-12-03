using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>Approval into projects, and their draft posts, made once however often it is retried.</summary>
public sealed class ApprovalTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(int Projects, ProposalState State)> StoredAsync(int proposal)
    {
        await using var db = _world.Db();
        return (await db.Projects.CountAsync(Ct), (await db.Proposals.AsNoTracking().SingleAsync(p => p.Id == proposal, Ct)).State);
    }

    private void LeaseEnds() => _world.Clock.Advance(TimeSpan.FromSeconds(_world.Options.DraftLeaseSeconds + 1));

    [Fact]
    public async Task OneProposalBecomesSeveralProjectsEachWithItsDraft()
    {
        var proposal = await _world.SubmittedAsync();

        var result = await _world.ApproveAsync(proposal, Line(Politics), Line(Sport, "sport", "economy"));

        result.IsSuccess.ShouldBeTrue();
        result.Value.Proposal.State.ShouldBe("Approved");
        result.Value.Projects.Select(p => (p.State, p.SectionId, p.PostId))
            .ShouldBe([("Approved", Politics, 100), ("Approved", Sport, 101)]);
        result.Value.Projects[0].Categories.ShouldBe(["politics"]); // the proposal's suggestion
        result.Value.Projects[1].Categories.ShouldBe(["sport", "economy"]);
        result.Value.Projects.ShouldAllBe(p => p.DraftError == null && !p.DraftPending);

        var draft = _world.Content.Asked[0];
        draft.Title.ShouldBe("A story");
        draft.Body.ShouldBe("Words");
        draft.KindVersion.ShouldBe(3);
        draft.Content.GetProperty("headline").GetString().ShouldBe("A story");

        var events = await _world.OutboxAsync();
        events.Count(e => e.Type == NewsRoomEventTypes.ProposalDecided).ShouldBe(1);
        events.Count(e => e.Type == NewsRoomEventTypes.ProjectStateChanged).ShouldBe(2);
        events.Count(e => e.Type == NewsRoomEventTypes.WorkItemAssigned).ShouldBe(2);
        events.ShouldNotContain(e => e.Type == NewsRoomEventTypes.WorkItemStateChanged);

        var ready = events.Where(e => e.Type == NewsRoomEventTypes.ProjectApproved).ToList();
        ready.Count.ShouldBe(2);
        var sport = ready.Single(e => e.DataAs<ProjectApproved>().SectionId == Sport);
        var data = sport.DataAs<ProjectApproved>();
        sport.Subject.ShouldBe(NewsRoomEventTypes.ProjectSubject(data.ProjectId));
        sport.UnitPath.ShouldBe(PathOf(Sport));
        data.PostId.ShouldBe(101);
        data.PostPublicId.ShouldBe("pub-101");
        data.ApprovalNumber.ShouldBe(1);
        data.AuthorId.ShouldBe("author");
        data.ProposalUnitPath.ShouldBe(DepartmentPath);
        data.Note.ShouldBe("Go");

        var assigned = events.First(e => e.Type == NewsRoomEventTypes.WorkItemAssigned);
        var item = assigned.DataAs<WorkItemAssigned>().Item;
        item.Ref.Module.ShouldBe("newsroom");
        item.Ref.Type.ShouldBe("project");
        assigned.Subject.ShouldBe(NewsRoomWorkItems.RefOf(Guid.Parse(item.Ref.Id)));
    }

    [Fact]
    public async Task ABadLineSavesNothingAndNamesTheField()
    {
        var proposal = await _world.SubmittedAsync();
        (ApprovalLine Line, string Field)[] bad =
        [
            (new("post.unknown", Sport, ["sport"]), "projects[1].postKind"),
            (Line(Department, "sport"), "projects[1].sectionId"),
            (Line(Guid.NewGuid(), "sport"), "projects[1].sectionId"),
            (Line(Sport, "nope"), "projects[1].categories"),
            (Line(Sport, "sport", "other-press"), "projects[1].categories")
        ];

        foreach (var (line, field) in bad)
        {
            var result = await _world.ApproveAsync(proposal, Line(Politics), line);

            result.Status.ShouldBe(ResultStatus.Invalid);
            result.ValidationErrors.Single().Identifier.ShouldBe(field);
        }
        (await _world.ApproveAsync(proposal)).Status.ShouldBe(ResultStatus.Invalid);
        (await StoredAsync(proposal.Id)).ShouldBe((0, ProposalState.Submitted));
        _world.Content.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task ATermThatSeveralPressesHaveIsFiledInThePressTheLineNames()
    {
        var proposal = await _world.SubmittedAsync();

        var unsaid = await _world.ApproveAsync(proposal, Line(Sport, "7"));
        unsaid.Status.ShouldBe(ResultStatus.Invalid);
        unsaid.ValidationErrors.Single().Identifier.ShouldBe("projects[0].pressId");
        unsaid.ValidationErrors.Single().ErrorMessage.ShouldContain("daily, weekly");

        var wrong = await _world.ApproveAsync(proposal, Line(Sport, "7", "sport") with { PressId = "weekly" });
        wrong.ValidationErrors.Single().Identifier.ShouldBe("projects[0].pressId");
        (await StoredAsync(proposal.Id)).ShouldBe((0, ProposalState.Submitted));

        var result = await _world.ApproveAsync(proposal, Line(Sport, "7") with { PressId = "weekly" }, Line(Politics, "7", "politics"));

        result.IsSuccess.ShouldBeTrue();
        result.Value.Projects.Select(p => p.PressId).ShouldBe(["weekly", "daily"]); // the second: only daily has both
        _world.Content.Asked.Select(d => d.PressId).ShouldBe(["weekly", "daily"]);
    }

    [Fact]
    public async Task ACorrectionToATermOfSeveralPressesKeepsTheProjectsPress()
    {
        var project = await _world.ProjectAsync(); // daily
        var waiting = (await _world.ReportAsync(project.Id, "NeedsModeration", reason: "Wrong category")).Value;

        var corrected = await _world.FixAsync(project.Id, waiting.Version, categories: ["7"]);

        corrected.IsSuccess.ShouldBeTrue();
        corrected.Value.PressId.ShouldBe("daily");
        corrected.Value.Categories.ShouldBe(["7"]);
    }

    [Fact]
    public async Task AnUnreachableServiceSavesNothing()
    {
        var proposal = await _world.SubmittedAsync();
        _world.Kinds.Down = true;

        (await _world.ApproveAsync(proposal, Line(Politics))).Status.ShouldBe(ResultStatus.Unavailable);

        (await StoredAsync(proposal.Id)).ShouldBe((0, ProposalState.Submitted));
    }

    [Fact]
    public async Task OnlyAModeratorOfTheProposalsUnitApproves()
    {
        var proposal = await _world.SubmittedAsync();
        _world.User = "outsider";
        _world.Grant("outsider", NewsRoomPermissions.Moderate, $"unit:{Sport:N}");

        (await _world.ApproveAsync(proposal, Line(Sport, "sport"))).IsSuccess.ShouldBeFalse();

        (await StoredAsync(proposal.Id)).ShouldBe((0, ProposalState.Submitted));
    }

    [Fact]
    public async Task AnApprovalThatLosesTheRaceSavesNoProjectAndNoEvent()
    {
        var proposal = await _world.SubmittedAsync();
        // Someone returns the proposal while this approval is checking its choices.
        _world.Content.WhileChecking = async () =>
        {
            _world.Content.WhileChecking = null;
            await using var db = _world.Db();
            (await db.Proposals.SingleAsync(p => p.Id == proposal.Id, Ct)).Return("second", "Not yet", _world.Clock.GetUtcNow());
            await db.SaveChangesAsync(Ct);
        };
        var before = (await _world.OutboxAsync()).Count;

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => _world.ApproveAsync(proposal, Line(Politics)));

        (await StoredAsync(proposal.Id)).ShouldBe((0, ProposalState.Returned));
        (await _world.OutboxAsync()).Count.ShouldBe(before + 1); // the return only
        _world.Content.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task ARefusedDraftLeavesTheApprovalAndCanBeAskedAgain()
    {
        _world.Content.Next.Enqueue(Create.Refused);

        var project = await _world.ProjectAsync();

        project.State.ShouldBe("Approved");
        project.PostId.ShouldBeNull();
        project.DraftPending.ShouldBeFalse();
        project.DraftError!.ShouldContain("not an author");
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).ShouldBeEmpty();

        var again = await _world.DraftAsync(project.Id, project.Version);

        again.Value.PostId.ShouldBe(100);
        again.Value.DraftError.ShouldBeNull();
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task APostWhoseAnswerWasLostIsReturnedToTheRetry()
    {
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var project = await _world.ProjectAsync();
        project.PostId.ShouldBeNull();
        project.DraftPending.ShouldBeTrue();

        // While the first request may still be running, nothing else is sent.
        (await _world.DraftAsync(project.Id, project.Version)).Status.ShouldBe(ResultStatus.Conflict);
        LeaseEnds();
        var again = await _world.DraftAsync(project.Id, project.Version);

        again.Value.PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(1);
        _world.Content.Asked.Count.ShouldBe(2);
        _world.Content.Keys.Distinct().ShouldHaveSingleItem().Length.ShouldBeLessThanOrEqualTo(200);
        _world.Content.Searches.ShouldBe(0);
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).ShouldHaveSingleItem();

        // A repeat with the old version answers with the post that is there.
        (await _world.DraftAsync(project.Id, project.Version)).Value.PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task WhenNothingWasMadeTheRetryMakesOnePost()
    {
        _world.Content.Next.Enqueue(Create.Down);
        var project = await _world.ProjectAsync();
        project.DraftPending.ShouldBeTrue();
        LeaseEnds();

        (await _world.DraftAsync(project.Id, project.Version)).Value.PostId.ShouldBe(100);

        _world.Content.Posts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ARefusedRetryKeepsTheEarlierRequestRemembered()
    {
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var project = await _world.ProjectAsync();
        LeaseEnds();
        _world.Content.Next.Enqueue(Create.Refused);

        // A 403 may come from in front of Content, before it looked the key up.
        (await _world.DraftAsync(project.Id, project.Version)).Status.ShouldBe(ResultStatus.Unavailable);

        var kept = await _world.ReadAsync(project.Id);
        kept.DraftPending.ShouldBeTrue();
        kept.DraftError!.ShouldContain("not an author");
        LeaseEnds();
        (await _world.DraftAsync(project.Id, kept.Version)).Value.PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ARetryContentItselfRefusesForgetsTheEarlierRequest()
    {
        _world.Content.Next.Enqueue(Create.Down);
        var project = await _world.ProjectAsync();
        LeaseEnds();
        _world.Content.Next.Enqueue(Create.Conflict);

        (await _world.DraftAsync(project.Id, project.Version)).Status.ShouldBe(ResultStatus.Conflict);

        var cleared = await _world.ReadAsync(project.Id);
        cleared.DraftPending.ShouldBeFalse();
        cleared.DraftError!.ShouldContain("Unknown category");
    }

    [Fact]
    public async Task ARetryThatCannotBeAskedKeepsTheEarlierRequestRemembered()
    {
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var project = await _world.ProjectAsync();
        LeaseEnds();
        _world.Kinds.Down = true;

        (await _world.DraftAsync(project.Id, project.Version)).Status.ShouldBe(ResultStatus.Unavailable);
        var kept = await _world.ReadAsync(project.Id);
        kept.DraftPending.ShouldBeTrue();
        _world.Kinds.Down = false;
        _world.Kinds.None = true;
        (await _world.DraftAsync(project.Id, kept.Version)).Status.ShouldBe(ResultStatus.Unavailable);
        kept = await _world.ReadAsync(project.Id);
        kept.DraftPending.ShouldBeTrue();

        // Nothing was sent, so no lease has to pass.
        _world.Kinds.None = false;
        (await _world.DraftAsync(project.Id, kept.Version)).Value.PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AClaimFromBeforeTheKeyTakesOverItsPost()
    {
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var project = await _world.ProjectAsync();
        await _world.MadeBeforeKeysAsync(project.Id);
        LeaseEnds();

        var again = await _world.DraftAsync(project.Id, (await _world.ReadAsync(project.Id)).Version);

        again.Value.PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(1);
        _world.Content.Asked.Count.ShouldBe(1);
        _world.Content.Searches.ShouldBe(1);
    }

    [Fact]
    public async Task AClaimFromBeforeTheKeyWithNoPostMakesOne()
    {
        _world.Content.Next.Enqueue(Create.Down);
        var project = await _world.ProjectAsync();
        await _world.MadeBeforeKeysAsync(project.Id);
        LeaseEnds();
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var version = (await _world.ReadAsync(project.Id)).Version;

        // The keyed request is lost too: the next retry finds its post.
        (await _world.DraftAsync(project.Id, version)).Status.ShouldBe(ResultStatus.Unavailable);
        LeaseEnds();
        var again = await _world.DraftAsync(project.Id, (await _world.ReadAsync(project.Id)).Version);

        again.Value.PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AClaimFromBeforeTheKeyForgetsARefusalOnceTheSearchFoundNothing()
    {
        _world.Content.Next.Enqueue(Create.Down);
        var project = await _world.ProjectAsync();
        await _world.MadeBeforeKeysAsync(project.Id);
        LeaseEnds();
        _world.Content.Next.Enqueue(Create.Refused);

        (await _world.DraftAsync(project.Id, (await _world.ReadAsync(project.Id)).Version)).Status.ShouldBe(ResultStatus.Conflict);

        (await _world.ReadAsync(project.Id)).DraftPending.ShouldBeFalse();
    }

    [Fact]
    public async Task AFailedSearchKeepsAClaimFromBeforeTheKey()
    {
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var project = await _world.ProjectAsync();
        await _world.MadeBeforeKeysAsync(project.Id);
        LeaseEnds();
        _world.Content.Next.Clear();
        // The retry adopts nothing yet: Content's list is down.
        var broken = await _world.RequestAsync(r => new ValueTask<Result<Core.PostProjectAggregate.PostProject>>(
            BrokenSearchAsync(r, project.Id)));

        broken.Status.ShouldBe(ResultStatus.Unavailable);
        var kept = await _world.ReadAsync(project.Id);
        kept.DraftPending.ShouldBeTrue();

        (await _world.DraftAsync(project.Id, kept.Version)).Value.PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(1);
    }

    private async Task<Result<Core.PostProjectAggregate.PostProject>> BrokenSearchAsync(Request r, Guid id)
    {
        var drafts = new DraftPosts(r.Projects, r.Proposals, r.Saves, new SearchFails(), _world.Kinds,
            Microsoft.Extensions.Options.Options.Create(_world.Options), _world.Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DraftPosts>.Instance);
        var project = await r.Db.Projects.SingleAsync(p => p.Id == id, Ct);
        return await drafts.CreateAsync(project, "moderator", false, Ct);
    }

    private sealed class SearchFails : IContentPosts
    {
        public Task<IReadOnlyList<int>> MyDraftsAsync(string postKind, string primaryCategoryId, string title, CancellationToken ct) =>
            throw new ContentRefusedException(403, "refused for now");

        public Task<IReadOnlyList<ContentCategory>> CategoriesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<int> ProcessingMinutesAsync(string pressId, Guid sectionId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<ContentPost> CreateAsync(NewDraft draft, string idempotencyKey, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<ContentPost?> FindAsync(int postId, CancellationToken ct) => throw new NotSupportedException();
        public Task SetCategoriesAsync(int postId, int version, IReadOnlyList<string> categories, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task TheSearchNeverTakesAnotherProjectsPost()
    {
        _world.Content.Next.Enqueue(Create.Works);
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var result = await _world.ApproveAsync(await _world.SubmittedAsync(), Line(Politics), Line(Politics));
        var lost = result.Value.Projects[1];
        lost.DraftPending.ShouldBeTrue();
        result.Value.Projects.Count.ShouldBe(2);
        _world.Content.Keys.Distinct().Count().ShouldBe(2);
        await _world.MadeBeforeKeysAsync(lost.Id);
        LeaseEnds();

        var again = await _world.DraftAsync(lost.Id, (await _world.ReadAsync(lost.Id)).Version);

        again.Value.PostId.ShouldBe(101);
        result.Value.Projects[0].PostId.ShouldBe(100);
        _world.Content.Posts.Count.ShouldBe(2);
    }

    [Fact]
    public async Task AfterALostAnswerTheOtherDraftsWaitForARetry()
    {
        _world.Content.Next.Enqueue(Create.Down);

        var result = await _world.ApproveAsync(await _world.SubmittedAsync(), Line(Politics), Line(Sport, "sport"));

        result.IsSuccess.ShouldBeTrue();
        _world.Content.Asked.Count.ShouldBe(1);
        var untouched = result.Value.Projects[1];
        untouched.PostId.ShouldBeNull();
        untouched.DraftPending.ShouldBeFalse();
        (await _world.DraftAsync(untouched.Id, untouched.Version)).Value.PostId.ShouldNotBeNull();
    }

    [Fact]
    public async Task AnotherModeratorGoesAheadOnlyByAbandoningTheEarlierRequest()
    {
        _world.Content.Next.Enqueue(Create.Down);
        var project = await _world.ProjectAsync();
        LeaseEnds();
        _world.User = "second";

        var refused = await _world.DraftAsync(project.Id, project.Version);

        refused.Status.ShouldBe(ResultStatus.Conflict);
        refused.Errors.Single().ShouldContain("moderator");
        (await _world.DraftAsync(project.Id, project.Version, abandon: true)).Value.PostId.ShouldBe(100);
        _world.Content.Posts.Single().OwnerId.ShouldBe("second");
        _world.Content.Keys.Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task AbandoningAPostThatWasMadeMakesAnotherNotARefusal()
    {
        _world.Content.Next.Enqueue(Create.AnswerLost);
        var project = await _world.ProjectAsync();
        LeaseEnds();
        _world.User = "second";

        // The first moderator's key would answer 409 to another user; the second one has a key of their own.
        (await _world.DraftAsync(project.Id, project.Version, abandon: true)).Value.PostId.ShouldBe(101);

        _world.Content.Posts.Select(p => p.OwnerId).ShouldBe(["moderator", "second"]);
    }

    [Fact]
    public async Task AProjectWithoutADraftCanBeCorrectedThenDrafted()
    {
        _world.Content.Next.Enqueue(Create.Refused);
        var project = await _world.ProjectAsync();

        var corrected = await _world.FixAsync(project.Id, project.Version, section: Sport, categories: ["sport"]);

        corrected.Value.State.ShouldBe("Approved");
        corrected.Value.ApprovalNumber.ShouldBe(1);
        _world.Content.CategoriesSet.ShouldBeEmpty();
        (await _world.DraftAsync(project.Id, corrected.Value.Version)).Value.PostId.ShouldBe(100);
        _world.Content.Posts.Single().Categories.ShouldBe(["sport"]);
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectReapproved)).ShouldBeEmpty();
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).ShouldHaveSingleItem()
            .DataAs<ProjectApproved>().SectionId.ShouldBe(Sport);
    }
}
