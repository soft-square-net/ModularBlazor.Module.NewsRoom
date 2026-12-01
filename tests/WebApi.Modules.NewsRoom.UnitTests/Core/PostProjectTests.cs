using System.Text.Json;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.UnitTests.Core;

/// <summary>The PostProject aggregate's rules and the seed of its draft post.</summary>
public class PostProjectTests
{
    private static readonly DateTimeOffset Now = TestClock.Start;
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(90);
    private static readonly Guid Unit = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Other = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly string UnitPath = $"/11111111111111111111111111111111/{Unit:N}";

    private static Proposal Approved(string values = """{ "title": "A story" }""")
    {
        var proposal = Proposal.Create("author", Unit, UnitPath, JsonDocument.Parse(values).RootElement.Clone(), ["politics"], Now);
        proposal.Submit("author", 1, Now);
        proposal.Approve("moderator", null, Now);
        return proposal;
    }

    private static IReadOnlyList<IDomainEvent> Raised(PostProject project) => ((IHasDomainEvents)project).TakeDomainEvents();

    private static PostProject New() =>
        PostProject.Approve(Approved(), "post.news", Unit, UnitPath, ["politics", "economy"], "moderator", " Go ", Now);

    private static PostProject WithDraft()
    {
        var project = New();
        project.AttachDraft(7, "pub-7", Now);
        return project;
    }

    private static PostProject In(ProjectState state)
    {
        var project = WithDraft();
        ProjectState[] path = state switch
        {
            ProjectState.Approved => [],
            ProjectState.InProduction => [ProjectState.InProduction],
            ProjectState.NeedsModeration => [ProjectState.NeedsModeration],
            ProjectState.ReadyForDesk => [ProjectState.InProduction, ProjectState.ReadyForDesk],
            ProjectState.Scheduled => [ProjectState.InProduction, ProjectState.ReadyForDesk, ProjectState.Scheduled],
            ProjectState.Published => [ProjectState.InProduction, ProjectState.ReadyForDesk, ProjectState.Published],
            _ => []
        };
        foreach (var next in path) project.Report(next, project.ApprovalNumber, "why", "elsa", Now);
        if (state == ProjectState.Killed) project.Kill("moderator", "no", Now);
        project.State.ShouldBe(state);
        Raised(project);
        return project;
    }

    [Fact]
    public void AnApprovalKeepsWhatTheModeratorChoseAndAnnouncesTheProject()
    {
        var project = New();

        project.Id.ShouldNotBe(Guid.Empty);
        project.State.ShouldBe(ProjectState.Approved);
        project.ApprovalNumber.ShouldBe(1);
        project.Title.ShouldBe("A story");
        project.ApprovalNote.ShouldBe("Go");
        project.Categories.ShouldBe(["politics", "economy"]);
        project.PostId.ShouldBeNull();
        Raised(project).Select(e => e.GetType()).ShouldBe([typeof(ProjectWasAssigned), typeof(ProjectStateWasChanged)]);
    }

    [Fact]
    public void OnlyAnApprovedProposalHasProjects()
    {
        var draft = Proposal.Create("author", Unit, UnitPath, JsonDocument.Parse("""{ "title": "t" }""").RootElement.Clone(), null, Now);

        Should.Throw<DomainException>(() => PostProject.Approve(draft, "post.news", Unit, UnitPath, ["politics"], "m", null, Now));
    }

    [Fact]
    public void TheDraftMakesTheProjectReadyOnce()
    {
        var project = New();
        Raised(project);

        project.AttachDraft(7, "pub-7", Now);

        Raised(project).ShouldHaveSingleItem().ShouldBeOfType<ProjectWasReady>().Again.ShouldBeFalse();
        Should.Throw<DomainException>(() => project.AttachDraft(8, "pub-8", Now));
        Should.Throw<DomainException>(() => project.BeginDraft("moderator", Now, Lease, false));
    }

    [Fact]
    public void AProjectKilledWhileItsDraftWasMadeKeepsThePostAndStartsNothing()
    {
        var project = New();
        project.BeginDraft("moderator", Now, Lease, false);
        project.Kill("moderator", "not now", Now);
        Raised(project);

        project.AttachDraft(7, "pub-7", Now);

        project.PostId.ShouldBe(7);
        project.State.ShouldBe(ProjectState.Killed);
        Raised(project).ShouldBeEmpty();
    }

    [Fact]
    public void ARunningRequestBlocksAnotherUntilItsLeaseEnds()
    {
        var project = New();
        project.BeginDraft("moderator", Now, Lease, false).ShouldBeFalse();

        Should.Throw<DomainException>(() => project.BeginDraft("moderator", Now.AddSeconds(89), Lease, true));
        project.BeginDraft("moderator", Now.AddSeconds(91), Lease, false).ShouldBeTrue();
        project.DraftStartedAt.ShouldBe(Now); // the first unresolved request: its post may date from then
    }

    [Fact]
    public void AnotherUsersUnresolvedRequestHasToBeAbandonedExplicitly()
    {
        var project = New();
        project.BeginDraft("first", Now, Lease, false);
        var later = Now.AddMinutes(5);

        Should.Throw<DomainException>(() => project.BeginDraft("second", later, Lease, false)).Message.ShouldContain("first");
        project.BeginDraft("second", later, Lease, true).ShouldBeFalse();
        project.DraftBy.ShouldBe("second");
        project.DraftStartedAt.ShouldBe(later);
    }

    [Fact]
    public void ACertainFailureForgetsTheRequestAndAnUnknownOneKeepsIt()
    {
        var project = New();
        project.BeginDraft("moderator", Now, Lease, false);
        project.DraftUnknown("lost", release: false, Now);
        project.DraftPending.ShouldBeTrue();
        project.DraftLeaseUntil.ShouldNotBeNull();

        project.DraftNotMade("refused", Now);

        project.DraftPending.ShouldBeFalse();
        project.DraftLeaseUntil.ShouldBeNull();
        project.DraftError.ShouldBe("refused");
    }

    [Fact]
    public void TheDraftKeyStaysForARepeatAndChangesWhenANewPostIsWanted()
    {
        var project = New();
        Should.Throw<DomainException>(() => project.DraftKey());
        // As long as a user id may be: the key has to stay within Content's 200 characters.
        var moderator = new string('m', 450);
        project.BeginDraft(moderator, Now, Lease, false);
        var first = project.DraftKey();

        first.ShouldStartWith($"newsroom:project:{project.Id:N}:1:");
        first.Length.ShouldBeLessThanOrEqualTo(200);
        project.BeginDraft(moderator, Now.AddSeconds(91), Lease, false);
        project.DraftKey().ShouldBe(first);

        project.BeginDraft("second", Now.AddSeconds(200), Lease, true);
        project.DraftKey().ShouldNotBe(first);

        // Nothing came of it; the next approval wants a post of its own.
        project.DraftNotMade("refused", Now);
        project.Report(ProjectState.NeedsModeration, 1, "why", "elsa", Now);
        project.Fix("post.news", Unit, UnitPath, ["politics"], "moderator", null, Now);
        project.BeginDraft(moderator, Now.AddSeconds(300), Lease, false);
        project.DraftKey().ShouldNotBe(first);
        project.DraftKey().ShouldStartWith($"newsroom:project:{project.Id:N}:2:");

        var other = New();
        other.BeginDraft(moderator, Now, Lease, false);
        other.DraftKey().ShouldNotBe(first);
    }

    [Fact]
    public void OnlyANewClaimIsKeyed()
    {
        var project = New();
        project.DraftKeyed.ShouldBeFalse();
        project.BeginDraft("moderator", Now, Lease, false);
        project.DraftKeyed.ShouldBeTrue();

        project.DraftNotMade("refused", Now);
        project.DraftKeyed.ShouldBeFalse();
        project.BeginDraft("moderator", Now, Lease, false);
        project.AttachDraft(7, "pub-7", Now);
        project.DraftKeyed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(ProjectState.Approved, ProjectState.InProduction, true)]
    [InlineData(ProjectState.Approved, ProjectState.NeedsModeration, true)]
    [InlineData(ProjectState.Approved, ProjectState.ReadyForDesk, false)]
    [InlineData(ProjectState.Approved, ProjectState.Published, false)]
    [InlineData(ProjectState.InProduction, ProjectState.ReadyForDesk, true)]
    [InlineData(ProjectState.InProduction, ProjectState.NeedsModeration, true)]
    [InlineData(ProjectState.InProduction, ProjectState.Scheduled, false)]
    [InlineData(ProjectState.ReadyForDesk, ProjectState.InProduction, true)]
    [InlineData(ProjectState.ReadyForDesk, ProjectState.Scheduled, true)]
    [InlineData(ProjectState.ReadyForDesk, ProjectState.Published, true)]
    [InlineData(ProjectState.ReadyForDesk, ProjectState.NeedsModeration, true)]
    [InlineData(ProjectState.Scheduled, ProjectState.Published, true)]
    [InlineData(ProjectState.Scheduled, ProjectState.NeedsModeration, true)]
    [InlineData(ProjectState.Scheduled, ProjectState.ReadyForDesk, false)]
    [InlineData(ProjectState.NeedsModeration, ProjectState.InProduction, false)]
    [InlineData(ProjectState.Published, ProjectState.NeedsModeration, false)]
    [InlineData(ProjectState.Killed, ProjectState.InProduction, false)]
    public void TheWorkflowFollowsTheTransitions(ProjectState from, ProjectState to, bool allowed)
    {
        var project = In(from);

        if (!allowed)
        {
            Should.Throw<DomainException>(() => project.Report(to, 1, "why", "elsa", Now));
            project.State.ShouldBe(from);
            return;
        }
        project.Report(to, 1, "why", "elsa", Now).ShouldBeTrue();
        project.State.ShouldBe(to);
        Raised(project).ShouldHaveSingleItem().ShouldBeOfType<ProjectStateWasChanged>().Previous.ShouldBe(from);
    }

    [Fact]
    public void ARepeatedReportChangesNothingAndAnOldApprovalIsRefused()
    {
        var project = In(ProjectState.InProduction);
        var version = project.Version;

        project.Report(ProjectState.InProduction, 1, null, "elsa", Now).ShouldBeFalse();
        project.Version.ShouldBe(version);
        Raised(project).ShouldBeEmpty();
        Should.Throw<DomainException>(() => project.Report(ProjectState.InProduction, 2, null, "elsa", Now));
    }

    [Theory]
    [InlineData(ProjectState.Approved)]
    [InlineData(ProjectState.Killed)]
    public void ApprovingAndKillingAreNotWorkflowReports(ProjectState state) =>
        Should.Throw<DomainException>(() => WithDraft().Report(state, 1, "why", "elsa", Now));

    [Fact]
    public void WithoutADraftTheWorkflowCanOnlyAskForTheModerator()
    {
        var project = New();

        Should.Throw<DomainException>(() => project.Report(ProjectState.InProduction, 1, null, "elsa", Now));
        Should.Throw<DomainException>(() => project.Report(ProjectState.NeedsModeration, 1, " ", "elsa", Now));
        project.Report(ProjectState.NeedsModeration, 1, "Wrong Section", "elsa", Now).ShouldBeTrue();
        project.StateReason.ShouldBe("Wrong Section");
    }

    [Fact]
    public void AFixFromNeedsModerationApprovesAgain()
    {
        var project = In(ProjectState.NeedsModeration);

        project.Fix("post.news", Other, $"/{Other:N}", ["sport"], "second", "Moved", Now);

        project.State.ShouldBe(ProjectState.Approved);
        project.ApprovalNumber.ShouldBe(2);
        project.ApprovedBy.ShouldBe("second");
        project.Categories.ShouldBe(["sport"]);
        var raised = Raised(project);
        raised.OfType<ProjectWasReady>().ShouldHaveSingleItem().Again.ShouldBeTrue();
        raised.OfType<ProjectWasAssigned>().ShouldHaveSingleItem().PreviousSectionId.ShouldBe(Unit);
    }

    [Fact]
    public void TheKindStaysOnceThePostExists() =>
        Should.Throw<DomainException>(() =>
            In(ProjectState.NeedsModeration).Fix("post.video", Unit, UnitPath, ["politics"], "moderator", null, Now));

    [Fact]
    public void AProjectWithoutItsDraftCanBeCorrectedWithoutANewApproval()
    {
        var project = New();
        Raised(project);

        project.Fix("post.video", Unit, UnitPath, ["sport"], "moderator", null, Now);

        project.PostKind.ShouldBe("post.video");
        project.ApprovalNumber.ShouldBe(1);
        // No approval or state change: only the live boards and read copies hear of it.
        Raised(project).ShouldHaveSingleItem().ShouldBeOfType<ProjectDetailsWereChanged>();
    }

    [Fact]
    public void NothingIsCorrectedWhileTheDraftsOutcomeIsUnknownOrInProduction()
    {
        var pending = New();
        pending.BeginDraft("moderator", Now, Lease, false);

        Should.Throw<DomainException>(() => pending.CheckCanFix(null));
        Should.Throw<DomainException>(() => In(ProjectState.InProduction).CheckCanFix(null));
    }

    [Theory]
    [InlineData(ProjectState.Approved)]
    [InlineData(ProjectState.InProduction)]
    [InlineData(ProjectState.NeedsModeration)]
    [InlineData(ProjectState.ReadyForDesk)]
    [InlineData(ProjectState.Scheduled)]
    public void AModeratorKillsBeforePublication(ProjectState from)
    {
        var project = In(from);

        Should.Throw<DomainException>(() => project.Kill("moderator", null, Now));
        project.Kill("moderator", "Overtaken", Now);

        project.State.ShouldBe(ProjectState.Killed);
        project.StateReason.ShouldBe("Overtaken");
    }

    [Theory]
    [InlineData(ProjectState.Published)]
    [InlineData(ProjectState.Killed)]
    public void AFinalProjectStaysThatWay(ProjectState state) =>
        Should.Throw<DomainException>(() => In(state).Kill("moderator", "late", Now));

    [Theory]
    [InlineData(ProjectState.Approved, "Published", ProjectState.Published)]
    [InlineData(ProjectState.NeedsModeration, "Published", ProjectState.Published)]
    [InlineData(ProjectState.Approved, "Scheduled", ProjectState.Scheduled)]
    [InlineData(ProjectState.InProduction, "Scheduled", ProjectState.Scheduled)]
    [InlineData(ProjectState.ReadyForDesk, "Scheduled", ProjectState.Scheduled)]
    [InlineData(ProjectState.NeedsModeration, "Scheduled", ProjectState.NeedsModeration)]
    [InlineData(ProjectState.InProduction, "Submitted", ProjectState.InProduction)]
    [InlineData(ProjectState.Killed, "Published", ProjectState.Killed)]
    [InlineData(ProjectState.Killed, "Scheduled", ProjectState.Killed)]
    [InlineData(ProjectState.Published, "Scheduled", ProjectState.Published)]
    [InlineData(ProjectState.Scheduled, "Approved", ProjectState.ReadyForDesk)]
    [InlineData(ProjectState.Scheduled, "AwaitingDeskReapproval", ProjectState.ReadyForDesk)]
    // Newer news can overtake the unschedule's: the post is already further along.
    [InlineData(ProjectState.Scheduled, "Submitted", ProjectState.ReadyForDesk)]
    [InlineData(ProjectState.Scheduled, "InReview", ProjectState.ReadyForDesk)]
    [InlineData(ProjectState.Scheduled, "Returned", ProjectState.InProduction)]
    [InlineData(ProjectState.ReadyForDesk, "Returned", ProjectState.InProduction)]
    // The state alone never takes a publication back: an edit of a published post waits for the desk, and stays live.
    [InlineData(ProjectState.Published, "AwaitingDeskReapproval", ProjectState.Published)]
    [InlineData(ProjectState.Scheduled, null, ProjectState.Scheduled)]
    [InlineData(ProjectState.NeedsModeration, "Approved", ProjectState.NeedsModeration)]
    public void ContentsPublicationIsFollowed(ProjectState from, string? postState, ProjectState expected)
    {
        var project = In(from);

        project.ReflectPostState(postState, 5, "desk", Now).ShouldBe(expected != from);

        project.State.ShouldBe(expected);
    }

    [Theory]
    [InlineData(ProjectState.Published, ProjectState.ReadyForDesk)]
    [InlineData(ProjectState.Scheduled, ProjectState.ReadyForDesk)]
    [InlineData(ProjectState.Approved, ProjectState.Approved)]
    [InlineData(ProjectState.InProduction, ProjectState.InProduction)]
    [InlineData(ProjectState.NeedsModeration, ProjectState.NeedsModeration)]
    [InlineData(ProjectState.ReadyForDesk, ProjectState.ReadyForDesk)]
    [InlineData(ProjectState.Killed, ProjectState.Killed)]
    public void ATakeDownReturnsAPublicationToTheDesk(ProjectState from, ProjectState expected)
    {
        var project = In(from);

        project.ReflectUnpublished(5, "desk", Now).ShouldBe(expected != from);

        project.State.ShouldBe(expected);
        if (expected != from) project.StateReason.ShouldBeNull();
    }

    [Fact]
    public void ATakeDownAndItsStateNewsWorkInEitherOrder()
    {
        var stateFirst = In(ProjectState.Published);
        stateFirst.ReflectPostState("AwaitingDeskReapproval", 6, "desk", Now).ShouldBeFalse();
        stateFirst.ReflectUnpublished(6, "desk", Now).ShouldBeTrue();
        stateFirst.State.ShouldBe(ProjectState.ReadyForDesk);

        var takeDownFirst = In(ProjectState.Published);
        takeDownFirst.ReflectUnpublished(6, "desk", Now).ShouldBeTrue();
        takeDownFirst.ReflectPostState("AwaitingDeskReapproval", 6, "desk", Now).ShouldBeFalse();
        takeDownFirst.ReflectUnpublished(6, "desk", Now).ShouldBeFalse(); // delivered again
        takeDownFirst.State.ShouldBe(ProjectState.ReadyForDesk);
    }

    [Fact]
    public void AnOlderTakeDownDoesNotUndoALaterPublication()
    {
        var project = In(ProjectState.ReadyForDesk);
        project.ReflectPostState("Published", 9, "desk", Now).ShouldBeTrue();

        project.ReflectUnpublished(7, "desk", Now).ShouldBeFalse();

        project.State.ShouldBe(ProjectState.Published);
    }

    [Fact]
    public void ATakenDownProjectCanBeKilledOrPublishedAgain()
    {
        var killed = In(ProjectState.Published);
        killed.ReflectUnpublished(6, "desk", Now);
        killed.Kill("moderator", "Legal", Now);
        killed.State.ShouldBe(ProjectState.Killed);

        var again = In(ProjectState.Published);
        again.ReflectUnpublished(6, "desk", Now);
        again.ReflectPostState("Published", 8, "desk", Now).ShouldBeTrue();
        again.State.ShouldBe(ProjectState.Published);
    }

    [Fact]
    public void AScheduleTheProjectCannotFollowYetStillCountsAsAChange()
    {
        var project = In(ProjectState.NeedsModeration);
        var version = project.Version;

        project.ReflectPostState("Scheduled", 5, "desk", Now).ShouldBeFalse();

        // A fix decided before the news must not be saved over it: the concurrency token moved, with no event.
        project.Version.ShouldBeGreaterThan(version);
        Raised(project).ShouldBeEmpty();
    }

    [Fact]
    public void AScheduleTakenBackBeforeTheFixLeavesTheProjectApproved()
    {
        var project = In(ProjectState.NeedsModeration);
        project.ReflectPostState("Scheduled", 5, "desk", Now);
        project.ReflectPostState("AwaitingDeskReapproval", 6, "desk", Now);

        project.Fix("post.news", Unit, UnitPath, ["politics"], "moderator", null, Now);

        project.State.ShouldBe(ProjectState.Approved);
    }

    [Fact]
    public void ContentsOlderEventsAreIgnored()
    {
        var project = In(ProjectState.ReadyForDesk);
        project.ReflectPostState("Accepted", 9, "desk", Now);

        project.ReflectPostState("Published", 8, "desk", Now).ShouldBeFalse();
        project.ReflectCategories(["sport"], 4, Now).ShouldBeTrue();
        project.ReflectCategories(["culture"], 3, Now).ShouldBeFalse();

        project.State.ShouldBe(ProjectState.ReadyForDesk);
        project.Categories.ShouldBe(["sport"]);
    }

    [Fact]
    public void AUnitMoveRebasesBothPaths()
    {
        var project = New();
        var moved = $"/aaaa/{Unit:N}";

        project.RebaseUnit(UnitPath, moved).ShouldBeTrue();

        project.SectionPath.ShouldBe(moved);
        project.ProposalUnitPath.ShouldBe(moved);
        project.RebaseUnit(UnitPath, "/bbbb").ShouldBeFalse();
    }

    // ---- the draft's seed ----

    private static NewDraft Seed(string values, params (string Key, string Kind)[] kind)
    {
        var project = PostProject.Approve(Approved(values), "post.news", Unit, UnitPath, ["politics"], "moderator", null, Now);
        return DraftSeed.Of(project, new PostKindInfo("post.news", 3), kind.ToDictionary(v => v.Key, v => v.Kind), values);
    }

    [Fact]
    public void TheSeedCopiesWhatTheKindCanHold()
    {
        var draft = Seed("""{ "title": "A story", "image": { "assetId": "a" }, "body": "<p>Words</p>", "extra": 1 }""",
            ("headline", "Text"), ("image", "Asset"), ("body", "RichText"));

        draft.PostKind.ShouldBe("post.news");
        draft.KindVersion.ShouldBe(3);
        draft.Title.ShouldBe("A story");
        draft.Body.ShouldBe("");
        draft.Categories.ShouldBe(["politics"]);
        draft.Content.EnumerateObject().Select(p => p.Name).ShouldBe(["headline", "image", "body"], ignoreOrder: true);
        draft.Content.GetProperty("headline").GetString().ShouldBe("A story");
    }

    [Theory]
    [InlineData("<p>First &amp; <strong>second</strong></p><p>Third<br/>Fourth</p>", "First & second\nThird\nFourth")]
    [InlineData("<h2>العنوان</h2>\n\n<ul><li>نقطة</li></ul>", "العنوان\n\nنقطة")]
    [InlineData("2 < 3 and 5 > 4 &amp; so on", "2 < 3 and 5 > 4 &amp; so on")]
    public void RichTextGoesToThePlainBodyWithoutItsTags(string html, string plain) =>
        Seed(System.Text.Json.JsonSerializer.Serialize(new { title = "A story", body = html })).Body.ShouldBe(plain);

    [Fact]
    public void ATextBodyTheKindCannotHoldGoesToThePlainBody()
    {
        var draft = Seed("""{ "title": "A story", "body": "Plain words", "image": null }""", ("image", "Asset"));

        draft.Body.ShouldBe("Plain words");
        draft.Content.EnumerateObject().ShouldBeEmpty();
    }
}
