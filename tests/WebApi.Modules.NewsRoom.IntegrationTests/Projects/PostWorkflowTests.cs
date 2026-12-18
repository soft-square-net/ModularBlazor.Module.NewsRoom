using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Testing;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Access;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>
/// The workflows listed per post kind and press, who changes them, and the choice a post is approved with. The categories
/// politics, economy and sport are of the press "daily", other-press of "weekly".
/// </summary>
public sealed class PostWorkflowTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public PostWorkflowTests()
    {
        _world.Grant("admin", NewsRoomPermissions.Manage);
        _world.Grant("daily-admin", NewsRoomPermissions.Manage, "press:daily");
        _world.Grant("weekly-admin", NewsRoomPermissions.Manage, "press:weekly");
        _world.Grant("unit-manager", NewsRoomPermissions.Manage, $"unit:{Department:N}");
    }

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<T> AsAsync<T>(string user, Func<Request, ValueTask<T>> run)
    {
        var before = _world.User;
        _world.User = user;
        try { return await _world.RequestAsync(run); }
        finally { _world.User = before; }
    }

    private static ITenantContext Acme()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns("acme");
        return tenant;
    }

    private Task<Result<PostWorkflowDto>> ListAsync(string definition, string? press = null, bool isDefault = false,
        string user = "admin", int? version = 1, string kind = "post.news") =>
        AsAsync(user, r => new CreatePostWorkflowHandler(r.PostWorkflows, r.WorkflowAccess, _world.Content, Acme(), _world.Clock,
                NullLogger<CreatePostWorkflowHandler>.Instance)
            .Handle(new CreatePostWorkflowCommand(kind, press, definition, version, definition, null, isDefault), Ct));

    private async Task<PostWorkflowDto> ListedAsync(string definition, string? press = null, bool isDefault = false)
    {
        var result = await ListAsync(definition, press, isDefault);
        result.IsSuccess.ShouldBeTrue();
        return result.Value;
    }

    private Task<Result<PostWorkflowDto>> ChangeAsync(PostWorkflowDto entry, string definition, bool isDefault, string user = "admin",
        int version = 2) =>
        AsAsync(user, r => new UpdatePostWorkflowHandler(r.PostWorkflows, r.WorkflowAccess, _world.Clock)
            .Handle(new UpdatePostWorkflowCommand(entry.Id, entry.Version, definition, version, definition, "مسار", isDefault), Ct));

    private Task<Result> RemoveAsync(PostWorkflowDto entry, string user = "admin") =>
        AsAsync(user, r => new DeletePostWorkflowHandler(r.PostWorkflows, r.WorkflowAccess)
            .Handle(new DeletePostWorkflowCommand(entry.Id, entry.Version), Ct));

    private Task<Result<PostWorkflowList>> EntriesAsync(string user) =>
        AsAsync(user, r => new ListPostWorkflowsHandler(r.PostWorkflows, r.WorkflowAccess).Handle(new ListPostWorkflowsQuery(), Ct));

    private Task<Result<WorkflowOptionsDto>> OptionsAsync(string press, string kind = "post.news") =>
        AsAsync("moderator", r => new GetWorkflowOptionsHandler(r.WorkflowChoices, r.WorkflowAccess)
            .Handle(new GetWorkflowOptionsQuery(kind, press), Ct));

    private async Task<Result<ApprovalDto>> ApproveWithAsync(int? workflow, string category = "politics") =>
        await _world.ApproveAsync(await _world.SubmittedAsync(), Line(Politics, category) with { WorkflowId = workflow });

    private async Task<ProjectDto> ApprovedAsync(int? workflow = null)
    {
        var result = await ApproveWithAsync(workflow);
        result.IsSuccess.ShouldBeTrue();
        return result.Value.Projects.Single();
    }

    private Task<Result<ProjectDto>> ChooseAsync(ProjectDto project, int workflow, string user = "moderator") =>
        AsAsync(user, r => new ChooseProjectWorkflowHandler(r.Projects, r.Access, r.WorkflowChoices,
                NewsRoomContexts.EventsFor(r.Db), r.Saves, r.Views, _world.Clock)
            .Handle(new ChooseProjectWorkflowCommand(project.Id, project.Version, workflow), Ct));

    private Task<Result<BindingResolution>> WorkflowOfAsync(Guid project) =>
        AsAsync("elsa", r => new GetProjectWorkflowHandler(r.Projects, r.Bindings, r.Access).Handle(new GetProjectWorkflowQuery(project), Ct));

    private Task<Result<ProjectDto>> AskAsync(Guid project, string user) =>
        AsAsync(user, r => new AskForWorkflowHandler(r.Projects, r.Bindings, r.Access, r.ProposalAccess, r.WorkflowAccess,
                NewsRoomContexts.EventsFor(r.Db), r.Saves, r.Views, NullLogger<AskForWorkflowHandler>.Instance)
            .Handle(new AskForWorkflowCommand(project), Ct));

    [Fact]
    public async Task TheDefaultFallsBackFromTheKindToAnyType()
    {
        async Task<int> DefaultAsync() => (await OptionsAsync("daily")).Value.DefaultId ?? 0;

        async Task<PostWorkflowDto> AnyAsync(string definition, string? press = null) =>
            (await ListAsync(definition, press, isDefault: true, kind: PostWorkflow.AnyKind)).Value;

        var anySystem = await AnyAsync("any-system");
        (await DefaultAsync()).ShouldBe(anySystem.Id);

        var anyPress = await AnyAsync("any-daily", "daily");
        (await DefaultAsync()).ShouldBe(anyPress.Id);
        (await OptionsAsync("weekly")).Value.DefaultId.ShouldBe(anySystem.Id);

        var kindSystem = await ListedAsync("news-system", isDefault: true);
        (await DefaultAsync()).ShouldBe(kindSystem.Id);

        var kindPress = await ListedAsync("news-daily", "daily", isDefault: true);
        (await DefaultAsync()).ShouldBe(kindPress.Id);

        // Another kind sees the entries for any type only; each of them is still offered to a kind with its own.
        (await OptionsAsync("daily", "post.recipe")).Value.Items.Select(i => i.Id).ShouldBe([anyPress.Id, anySystem.Id], true);
        (await OptionsAsync("daily", "post.recipe")).Value.DefaultId.ShouldBe(anyPress.Id);
        (await OptionsAsync("daily")).Value.Items.Count.ShouldBe(4);
    }

    [Fact]
    public async Task APostOfAKindWithNoEntryRunsTheWorkflowForAnyType()
    {
        var any = (await ListAsync("any", isDefault: true, kind: PostWorkflow.AnyKind)).Value;

        var project = await ApprovedAsync();

        var resolved = (await WorkflowOfAsync(project.Id)).Value;
        resolved.DefinitionId.ShouldBe(any.DefinitionId);
    }

    [Fact]
    public async Task APressAdminListsForTheirOwnPressOnly()
    {
        (await ListAsync("news", press: "daily", user: "daily-admin")).IsSuccess.ShouldBeTrue();

        (await ListAsync("news", press: "weekly", user: "daily-admin")).Status.ShouldBe(ResultStatus.Forbidden);
        (await ListAsync("news", user: "daily-admin")).Status.ShouldBe(ResultStatus.Forbidden);
        (await ListAsync("news", press: "system", user: "daily-admin")).Status.ShouldBe(ResultStatus.Forbidden);
        (await ListAsync("other", press: "daily", user: "unit-manager")).Status.ShouldBe(ResultStatus.Forbidden);
        (await ListAsync("other", press: "daily", user: "moderator")).Status.ShouldBe(ResultStatus.Forbidden);
        (await ListAsync("other", user: "")).Status.ShouldBe(ResultStatus.Unauthorized);

        (await EntriesAsync("admin")).Value.Items.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AnEntryNamesAPressOfContentAndAnExactVersion()
    {
        (await ListAsync("news", press: "no-such-press")).Status.ShouldBe(ResultStatus.Invalid);
        (await ListAsync("news", press: "daily/system")).Status.ShouldBe(ResultStatus.Invalid);
        (await ListAsync("news", version: null)).Status.ShouldBe(ResultStatus.Invalid);
        (await ListAsync("news", version: 0)).Status.ShouldBe(ResultStatus.Invalid);
        (await ListAsync("  ")).Status.ShouldBe(ResultStatus.Invalid);

        (await ListAsync("news")).IsSuccess.ShouldBeTrue();
        (await ListAsync("news")).Status.ShouldBe(ResultStatus.Conflict);
        (await ListAsync("news", version: 2)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AKindAndScopeHaveOneDefault()
    {
        var first = await ListedAsync("first", isDefault: true);
        var second = await ListedAsync("second", isDefault: true);
        var daily = await ListedAsync("daily", "daily", isDefault: true);

        var now = (await EntriesAsync("admin")).Value.Items;
        now.Where(w => w.IsDefault).Select(w => w.Id).ShouldBe([second.Id, daily.Id], ignoreOrder: true);

        // Moving the mark back by changing an entry, and taking it off.
        var again = (await ChangeAsync(now.Single(w => w.Id == first.Id), "first", isDefault: true)).Value;
        again.IsDefault.ShouldBeTrue();
        (await EntriesAsync("admin")).Value.Items.Where(w => w.IsDefault).Select(w => w.Id)
            .ShouldBe([first.Id, daily.Id], ignoreOrder: true);
        (await ChangeAsync(again, "first", isDefault: false)).Value.IsDefault.ShouldBeFalse();
        (await EntriesAsync("admin")).Value.Items.Single(w => w.IsDefault).Id.ShouldBe(daily.Id);
    }

    [Fact]
    public async Task WhoSeesAndChangesWhichEntries()
    {
        var system = await ListedAsync("system-news");
        var daily = await ListedAsync("daily-news", "daily");
        var weekly = await ListedAsync("weekly-news", "weekly");

        var mine = (await EntriesAsync("daily-admin")).Value;
        mine.ManagesAll.ShouldBeFalse();
        mine.ManagedPresses.ShouldBe(["daily"]);
        mine.Items.Select(w => (w.Id, w.CanChange)).ShouldBe([(system.Id, false), (daily.Id, true)], ignoreOrder: true);
        (await EntriesAsync("unit-manager")).Value.Items.ShouldBeEmpty();
        (await EntriesAsync("admin")).Value.Items.Count.ShouldBe(3);

        // Forged ids: the system's entry is read only, another press's does not exist for them.
        (await ChangeAsync(system, "mine", isDefault: true, user: "daily-admin")).Status.ShouldBe(ResultStatus.Forbidden);
        (await RemoveAsync(system, "daily-admin")).Status.ShouldBe(ResultStatus.Forbidden);
        (await ChangeAsync(weekly, "mine", isDefault: true, user: "daily-admin")).Status.ShouldBe(ResultStatus.NotFound);
        (await RemoveAsync(weekly, "daily-admin")).Status.ShouldBe(ResultStatus.NotFound);
        (await RemoveAsync(daily, "unit-manager")).Status.ShouldBe(ResultStatus.NotFound);
        (await RemoveAsync(weekly with { Id = 999 })).Status.ShouldBe(ResultStatus.NotFound);

        var changed = (await ChangeAsync(daily, "daily-news", isDefault: true, user: "daily-admin")).Value;
        (await RemoveAsync(daily, "daily-admin")).Status.ShouldBe(ResultStatus.Conflict); // an old version
        (await RemoveAsync(changed, "daily-admin")).IsSuccess.ShouldBeTrue();
        (await EntriesAsync("admin")).Value.Items.Count.ShouldBe(2);
    }

    [Fact]
    public async Task AnotherTenantsEntryDoesNotExist()
    {
        // The same database, as another tenant's request reads it: the platform's tenant filter.
        await using (var other = _world.Db())
        {
            var foreign = PostWorkflow.Create("post.news", null, "theirs", 1, "Theirs", null, "someone", Start);
            other.Add(foreign);
            await other.SaveChangesAsync(Ct);
            await other.Database.ExecuteSqlAsync($"UPDATE post_workflows SET TenantId = 'globex' WHERE Id = {foreign.Id}", Ct);
            var seen = new PostWorkflowDto(foreign.Id, "post.news", null, "theirs", 1, "Theirs", null, false, false, true,
                "someone", Start, 1);

            (await EntriesAsync("admin")).Value.Items.ShouldBeEmpty();
            (await ChangeAsync(seen, "mine", isDefault: true)).Status.ShouldBe(ResultStatus.NotFound);
            (await RemoveAsync(seen)).Status.ShouldBe(ResultStatus.NotFound);
            (await OptionsAsync("daily")).Value.Items.ShouldBeEmpty();
            var refused = await ApproveWithAsync(foreign.Id);
            refused.Status.ShouldBe(ResultStatus.Invalid);
            refused.ValidationErrors.ShouldHaveSingleItem().Identifier.ShouldBe("projects[0].workflowId");

            var waiting = await ApprovedAsync();
            waiting.NeedsWorkflow.ShouldBeTrue();
            (await ChooseAsync(waiting, foreign.Id)).Status.ShouldBe(ResultStatus.Invalid);
        }
    }

    [Fact]
    public async Task AModeratorIsOfferedThePressAndSystemWorkflowsWithThePressDefaultFirst()
    {
        var system = await ListedAsync("system-news", isDefault: true);
        var weekly = await ListedAsync("weekly-news", "weekly", isDefault: true);
        await ListedAsync("video", isDefault: false);

        var daily = (await OptionsAsync("daily")).Value;
        daily.DefaultId.ShouldBe(system.Id);
        daily.Items.Select(w => w.DefinitionId).ShouldBe(["system-news", "video"]);

        var own = await ListedAsync("daily-news", "daily", isDefault: true);
        (await OptionsAsync("daily")).Value.DefaultId.ShouldBe(own.Id);
        (await OptionsAsync("weekly")).Value.DefaultId.ShouldBe(weekly.Id);
        (await OptionsAsync("daily", "post.video")).Value.Items.ShouldBeEmpty();
        (await OptionsAsync("system")).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task AProjectKeepsTheWorkflowPressAndEndTimeItWasApprovedWith()
    {
        var system = await ListedAsync("system-news", isDefault: true);
        var own = await ListedAsync("daily-news", "daily");
        _world.Content.Times[("daily", Politics)] = 90;

        var chosen = await ApprovedAsync(own.Id);
        var preselected = await ApprovedAsync();

        chosen.PressId.ShouldBe("daily");
        chosen.WorkflowId.ShouldBe(own.Id);
        chosen.WorkflowDefinitionId.ShouldBe("daily-news");
        chosen.WorkflowDefinitionVersion.ShouldBe(1);
        chosen.EndsAt.ShouldBe(Start.AddMinutes(90));
        chosen.NeedsWorkflow.ShouldBeFalse();
        chosen.SetupError.ShouldBeNull();
        preselected.WorkflowId.ShouldBe(system.Id);

        var told = (await WorkflowOfAsync(chosen.Id)).Value;
        told.DefinitionId.ShouldBe("daily-news");
        told.DefinitionVersion.ShouldBe(1);
        told.EndsAt.ShouldBe(Start.AddMinutes(90));
        told.PressId.ShouldBe("daily");
        told.BindingId.ShouldBe(0);

        // Changing or removing the entry changes no project.
        await ChangeAsync(own, "daily-news", isDefault: false, version: 7);
        (await RemoveAsync(system)).IsSuccess.ShouldBeTrue();
        (await WorkflowOfAsync(chosen.Id)).Value.DefinitionVersion.ShouldBe(1);
        (await WorkflowOfAsync(preselected.Id)).Value.DefinitionId.ShouldBe("system-news");
    }

    [Fact]
    public async Task AWorkflowNotListedForTheKindAndPressIsRefusedAndNothingIsSaved()
    {
        await ListedAsync("system-news", isDefault: true);
        var weekly = await ListedAsync("weekly-news", "weekly");
        var video = (await ListAsync("video", kind: "post.video")).Value;

        foreach (var forged in new[] { weekly.Id, video.Id, 999, 0, -1 })
        {
            var refused = await ApproveWithAsync(forged);
            refused.Status.ShouldBe(ResultStatus.Invalid);
            refused.ValidationErrors.ShouldHaveSingleItem().Identifier.ShouldBe("projects[0].workflowId");
        }
        await using var db = _world.Db();
        (await db.Projects.CountAsync(Ct)).ShouldBe(0);
        _world.Content.Posts.ShouldBeEmpty();
        // The weekly press's own post may take it.
        (await ApproveWithAsync(weekly.Id, "other-press")).Value.Projects.Single().PressId.ShouldBe("weekly");
    }

    [Fact]
    public async Task WithoutADefaultTheModeratorHasToChoose()
    {
        await ListedAsync("one");

        var refused = await ApproveWithAsync(null);

        refused.Status.ShouldBe(ResultStatus.Invalid);
        refused.ValidationErrors.ShouldHaveSingleItem().Identifier.ShouldBe("projects[0].workflowId");
    }

    [Fact]
    public async Task WithoutContentsTimeNothingIsApproved()
    {
        _world.Content.TimesDown = true;

        (await ApproveWithAsync(null)).Status.ShouldBe(ResultStatus.Unavailable);

        await using var db = _world.Db();
        (await db.Projects.CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task AProjectApprovedWithoutAWorkflowGetsOneLaterAndOnlyOnce()
    {
        var project = await ApprovedAsync();
        project.NeedsWorkflow.ShouldBeTrue();
        project.SetupError.ShouldNotBeNull();
        (await WorkflowOfAsync(project.Id)).Status.ShouldBe(ResultStatus.Conflict);
        _world.Grant("admin", NewsRoomPermissions.Moderate);
        (await AskAsync(project.Id, "admin")).Status.ShouldBe(ResultStatus.Conflict);
        var entry = await ListedAsync("late");
        var other = await ListedAsync("other");
        var weekly = await ListedAsync("weekly-news", "weekly");

        (await ChooseAsync(project, weekly.Id)).Status.ShouldBe(ResultStatus.Invalid);
        (await ChooseAsync(project, entry.Id, "daily-admin")).Status.ShouldBe(ResultStatus.NotFound);
        var chosen = (await ChooseAsync(project, entry.Id)).Value;

        chosen.WorkflowDefinitionId.ShouldBe("late");
        chosen.NeedsWorkflow.ShouldBeFalse();
        chosen.SetupError.ShouldBeNull();
        chosen.EndsAt.ShouldBe(project.EndsAt);
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable)).ShouldHaveSingleItem()
            .Subject.ShouldBe(NewsRoomEventTypes.ProjectSubject(project.Id));
        (await ChooseAsync(chosen, other.Id)).Status.ShouldBe(ResultStatus.Conflict);
        (await _world.ReadAsync(project.Id)).WorkflowDefinitionId.ShouldBe("late");
    }

    [Fact]
    public async Task AskingAgainNeedsTheListTheWorkflowCameFrom()
    {
        var system = await ListedAsync("system-news");
        var daily = await ListedAsync("daily-news", "daily");
        foreach (var user in new[] { "admin", "daily-admin", "weekly-admin", "unit-manager" })
            _world.Grant(user, NewsRoomPermissions.Moderate);
        var ofSystem = await ApprovedAsync(system.Id);
        var ofDaily = await ApprovedAsync(daily.Id);

        (await AskAsync(ofSystem.Id, "daily-admin")).Status.ShouldBe(ResultStatus.Forbidden);
        (await AskAsync(ofDaily.Id, "weekly-admin")).Status.ShouldBe(ResultStatus.Forbidden);
        (await AskAsync(ofDaily.Id, "unit-manager")).Status.ShouldBe(ResultStatus.Forbidden);
        (await AskAsync(ofDaily.Id, "daily-admin")).IsSuccess.ShouldBeTrue();
        (await AskAsync(ofSystem.Id, "admin")).IsSuccess.ShouldBeTrue();
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task ACorrectionBeforeTheDraftChoosesAgainForANewPressOnly()
    {
        var daily = await ListedAsync("daily-news", "daily", isDefault: true);
        var second = await ListedAsync("daily-long", "daily");
        var weekly = await ListedAsync("weekly-news", "weekly", isDefault: true);
        _world.Content.Next.Enqueue(Create.Refused);
        var project = await ApprovedAsync();
        project.PostId.ShouldBeNull();

        // The same kind and press keep what was chosen; another cannot be asked for.
        (await _world.FixAsync(project.Id, project.Version, workflow: second.Id)).Status.ShouldBe(ResultStatus.Conflict);
        var same = (await _world.FixAsync(project.Id, project.Version, categories: ["economy"])).Value;
        same.WorkflowId.ShouldBe(daily.Id);

        (await _world.FixAsync(same.Id, same.Version, categories: ["other-press"], workflow: daily.Id)).Status
            .ShouldBe(ResultStatus.Invalid);
        var moved = (await _world.FixAsync(same.Id, same.Version, categories: ["other-press"])).Value;
        moved.PressId.ShouldBe("weekly");
        moved.WorkflowId.ShouldBe(weekly.Id);
        moved.EndsAt.ShouldBe(project.EndsAt);
    }

    [Fact]
    public async Task AProjectFromBeforeTheListTakesNoChoice()
    {
        var entry = await ListedAsync("late");
        var project = await ApprovedAsync(entry.Id);
        await _world.MadeBeforeChoiceAsync(project.Id);

        (await ChooseAsync(project, entry.Id)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task APostIsOneProjectsDraftOnly()
    {
        var first = await ApprovedAsync();
        first.PostId.ShouldNotBeNull();
        // Content answers the next request with the first project's post.
        var firstPost = _world.Content.Posts.Single();
        _world.Content.AlwaysAnswer = firstPost;

        var second = await ApprovedAsync();

        second.PostId.ShouldBeNull();
        second.DraftError.ShouldNotBeNull().ShouldContain(first.Id.ToString());
        (await _world.ReadAsync(first.Id)).PostId.ShouldBe(firstPost.Id);
    }

    [Fact]
    public async Task TheDatabaseRefusesASecondProjectForAPost()
    {
        var first = await ApprovedAsync();
        _world.Content.Next.Enqueue(Create.Refused);
        var second = await ApprovedAsync();

        // Two requests that both passed the check: only the unique key is left.
        await using var db = _world.Db();
        var project = await db.Projects.SingleAsync(p => p.Id == second.Id, Ct);
        project.AttachDraft(first.PostId!.Value, first.PostPublicId!, Start);

        (await new Infrastructure.Data.ProjectSaves(db).TrySaveAsync(project, Ct)).ShouldBeFalse();
        (await _world.ReadAsync(second.Id)).PostId.ShouldBeNull();
    }

    [Fact]
    public async Task AccessSaysWhichPressesAreManaged()
    {
        async Task<PermissionReach?> ManageAsync(string user) =>
            (await AsAsync(user, r => new GetMyAccessHandler(r.ProposalAccess, r.WorkflowAccess).Handle(new GetMyAccessQuery(), Ct)))
            .Value.Permissions.SingleOrDefault(p => p.Permission == NewsRoomPermissions.Manage);

        var press = (await ManageAsync("daily-admin")).ShouldNotBeNull();
        press.TenantWide.ShouldBeFalse();
        press.UnitIds.ShouldBeEmpty();
        press.PressIds.ShouldBe(["daily"]);
        (await ManageAsync("unit-manager")).ShouldNotBeNull().PressIds.ShouldBeNull();
    }
}
