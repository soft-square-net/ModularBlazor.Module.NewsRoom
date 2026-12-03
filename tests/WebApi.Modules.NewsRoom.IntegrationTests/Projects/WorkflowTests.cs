using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Testing;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>Workflow bindings and routing rules over the module's real data access.</summary>
public sealed class WorkflowTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public WorkflowTests() => _world.Grant("chief", NewsRoomPermissions.Manage);

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>These tests are of the bindings, which only projects from before the workflow list still use.</summary>
    private async Task<ProjectDto> LegacyProjectAsync()
    {
        var project = await _world.ProjectAsync();
        await _world.MadeBeforeChoiceAsync(project.Id);
        return (await ViewAsync(project.Id)).Value;
    }

    private async Task<T> AsAsync<T>(string user, Func<Request, ValueTask<T>> run)
    {
        var before = _world.User;
        _world.User = user;
        try { return await _world.RequestAsync(run); }
        finally { _world.User = before; }
    }

    private Task<Result<BindingDto>> BindAsync(Guid unit, string definition, string kind = "post.news", string type = "post",
        string user = "chief") =>
        AsAsync(user, r => new CreateBindingHandler(r.Bindings, r.Projects, r.ProposalAccess, _world.Units, r.Announcer, _world.Clock,
            NullLogger<CreateBindingHandler>.Instance).Handle(new CreateBindingCommand(type, kind, unit, definition, null), Ct));

    private Task<Result<BindingResolution>> ResolveAsync(Guid unit, string kind = "post.news", string type = "post") =>
        AsAsync("elsa", r => new ResolveBindingHandler(r.Bindings, _world.Units, NullLogger<ResolveBindingHandler>.Instance)
            .Handle(new ResolveBindingQuery(type, kind, unit), Ct));

    private Task<Result<BindingResolution>> WorkflowOfAsync(Guid project, string user = "elsa") =>
        AsAsync(user, r => new GetProjectWorkflowHandler(r.Projects, r.Bindings, r.Access).Handle(new GetProjectWorkflowQuery(project), Ct));

    private Task<Result<ProjectDto>> ViewAsync(Guid project) =>
        AsAsync("moderator", r => new GetProjectHandler(r.Projects, r.Access, r.Views).Handle(new GetProjectQuery(project), Ct));

    [Fact]
    public async Task ABindingIsInheritedDownTheTreeUntilAUnitHasItsOwn()
    {
        (await ResolveAsync(Politics)).Status.ShouldBe(ResultStatus.Conflict);

        (await BindAsync(Department, "department-news")).IsSuccess.ShouldBeTrue();
        var inherited = (await ResolveAsync(Politics)).Value;
        inherited.DefinitionId.ShouldBe("department-news");
        inherited.BoundUnitId.ShouldBe(Department);
        inherited.UnitId.ShouldBe(Politics);
        inherited.DefinitionVersion.ShouldBeNull();

        (await BindAsync(Politics, "politics-news")).IsSuccess.ShouldBeTrue();
        (await ResolveAsync(Politics)).Value.DefinitionId.ShouldBe("politics-news");
        (await ResolveAsync(Sport)).Value.DefinitionId.ShouldBe("department-news");
        // Another kind, and the other kind type, are bound on their own.
        (await ResolveAsync(Politics, "post.video")).Status.ShouldBe(ResultStatus.Conflict);
        (await ResolveAsync(Politics, "post.news", "content")).Status.ShouldBe(ResultStatus.Conflict);
        (await BindAsync(Department, "video-block", "block.video", "content")).IsSuccess.ShouldBeTrue();
        (await ResolveAsync(Sport, "block.video", "content")).Value.DefinitionId.ShouldBe("video-block");

        (await ResolveAsync(Guid.NewGuid())).Status.ShouldBe(ResultStatus.Invalid);
        (await ResolveAsync(Politics, "post.news", "page")).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task BindingsAreManagedOnTheirUnitAndKeptWithAVersion()
    {
        _world.Grant("desk", NewsRoomPermissions.Manage, $"unit:{Politics:N}");

        (await BindAsync(Department, "d", user: "desk")).Status.ShouldBe(ResultStatus.Forbidden);
        var mine = (await BindAsync(Politics, "p", user: "desk")).Value;
        (await BindAsync(Politics, "again")).Status.ShouldBe(ResultStatus.Conflict);
        (await BindAsync(Sport, "  ")).Status.ShouldBe(ResultStatus.Invalid);
        (await BindAsync(Department, "d")).IsSuccess.ShouldBeTrue();

        async Task<string[]> ListAs(string user, ListBindingsQuery query) =>
            [.. (await AsAsync(user, r => new ListBindingsHandler(r.Bindings, r.ProposalAccess).Handle(query, Ct)))
                .Value.Select(b => b.DefinitionId).Order()];
        (await ListAs("chief", new ListBindingsQuery())).ShouldBe(["d", "p"]);
        (await ListAs("desk", new ListBindingsQuery())).ShouldBe(["p"]);
        (await ListAs("chief", new ListBindingsQuery(UnitId: Politics))).ShouldBe(["p"]);
        (await ListAs("chief", new ListBindingsQuery(KindType: "content"))).ShouldBeEmpty();

        Task<Result<BindingDto>> Update(int version, string definition) => AsAsync("desk",
            r => new UpdateBindingHandler(r.Bindings, r.ProposalAccess, _world.Clock)
                .Handle(new UpdateBindingCommand(mine.Id, version, definition, 3), Ct));
        var changed = (await Update(mine.Version, "p2")).Value;
        changed.DefinitionId.ShouldBe("p2");
        changed.DefinitionVersion.ShouldBe(3);
        (await Update(mine.Version, "p3")).Status.ShouldBe(ResultStatus.Conflict);

        Task<Result> Delete(int version) => AsAsync("desk",
            r => new DeleteBindingHandler(r.Bindings, r.ProposalAccess).Handle(new DeleteBindingCommand(mine.Id, version), Ct));
        (await Delete(mine.Version)).Status.ShouldBe(ResultStatus.Conflict);
        (await Delete(changed.Version)).IsSuccess.ShouldBeTrue();
        (await Delete(changed.Version)).Status.ShouldBe(ResultStatus.NotFound);
        (await ResolveAsync(Politics)).Value.DefinitionId.ShouldBe("d");
    }

    [Fact]
    public async Task AProjectWithoutABindingSaysSoAndIsAnnouncedOnceItHasOne()
    {
        var project = await LegacyProjectAsync();
        project.SetupError.ShouldNotBeNull().ShouldContain("post.news");
        (await WorkflowOfAsync(project.Id)).Status.ShouldBe(ResultStatus.Conflict);
        (await WorkflowOfAsync(project.Id, "stranger")).Status.ShouldBe(ResultStatus.NotFound);
        // A binding of another kind, or beside the Section, changes nothing.
        await BindAsync(Department, "video", "post.video");
        await BindAsync(Sport, "sport");
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable)).ShouldBeEmpty();

        var binding = (await BindAsync(Department, "news")).Value;

        var announced = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable)).ShouldHaveSingleItem();
        announced.Subject.ShouldBe(NewsRoomEventTypes.ProjectSubject(project.Id));
        announced.UnitPath.ShouldBe(PathOf(Politics));
        var data = announced.DataAs<ProjectApproved>();
        data.ProjectId.ShouldBe(project.Id);
        data.PostId.ShouldBe(project.PostId!.Value);
        data.ApprovalNumber.ShouldBe(1);
        (await ViewAsync(project.Id)).Value.SetupError.ShouldBeNull();
        var workflow = (await WorkflowOfAsync(project.Id)).Value;
        workflow.BindingId.ShouldBe(binding.Id);
        workflow.UnitId.ShouldBe(Politics);
        workflow.BoundUnitId.ShouldBe(Department);

        // It had a binding already, so a nearer one announces nothing.
        await BindAsync(Politics, "politics-news");
        (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable)).Count.ShouldBe(1);
    }

    private Task<Result<ProjectDto>> AskAsync(Guid project, string user) =>
        AsAsync(user, r => new AskForWorkflowHandler(r.Projects, r.Bindings, r.Access, r.ProposalAccess, r.WorkflowAccess,
            NewsRoomContexts.EventsFor(r.Db), r.Saves, r.Views, NullLogger<AskForWorkflowHandler>.Instance)
            .Handle(new AskForWorkflowCommand(project), Ct));

    private async Task<int> AnnouncedAsync() => (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable)).Count;

    [Fact]
    public async Task TheWorkflowOfAnApprovedProjectCanBeAskedForAgain()
    {
        _world.Grant("chief", NewsRoomPermissions.Moderate);
        var project = await LegacyProjectAsync();
        (await AskAsync(project.Id, "chief")).Status.ShouldBe(ResultStatus.Conflict); // nothing is bound
        (await AnnouncedAsync()).ShouldBe(0);
        await BindAsync(Department, "news"); // announces it once; say the workflow service gave up on that
        (await AnnouncedAsync()).ShouldBe(1);

        var asked = (await AskAsync(project.Id, "chief")).Value;

        asked.State.ShouldBe("Approved");
        asked.Version.ShouldBe(project.Version);
        (await AnnouncedAsync()).ShouldBe(2);
        var last = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable))[^1];
        last.Subject.ShouldBe(NewsRoomEventTypes.ProjectSubject(project.Id));
        last.UnitPath.ShouldBe(PathOf(Politics));
        var data = last.DataAs<ProjectApproved>();
        data.ProjectId.ShouldBe(project.Id);
        data.PostId.ShouldBe(project.PostId!.Value);
        data.ApprovalNumber.ShouldBe(1);
    }

    [Fact]
    public async Task OnlyWhoManagesTheBindingThatAppliesAsksForTheWorkflow()
    {
        var project = await LegacyProjectAsync();
        await BindAsync(Department, "news");
        // Manages only the Section, below the binding that applies; reads the project as a moderator.
        _world.Grant("section", NewsRoomPermissions.Manage, $"unit:{Politics:N}");
        _world.Grant("section", NewsRoomPermissions.Moderate);

        (await AskAsync(project.Id, "section")).Status.ShouldBe(ResultStatus.Forbidden);
        (await AskAsync(project.Id, "moderator")).Status.ShouldBe(ResultStatus.Forbidden);
        // Manages the bindings but may not read the project: asking shows nothing of it.
        (await AskAsync(project.Id, "chief")).Status.ShouldBe(ResultStatus.NotFound);
        (await AnnouncedAsync()).ShouldBe(1);

        await BindAsync(Politics, "politics-news"); // now their own unit's binding applies
        (await AskAsync(project.Id, "section")).IsSuccess.ShouldBeTrue();
        (await AnnouncedAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task AProjectAWorkflowReportedOnIsNotAskedFor()
    {
        _world.Grant("chief", NewsRoomPermissions.Moderate);
        var project = await LegacyProjectAsync();
        await BindAsync(Department, "news");
        (await AsAsync("elsa", r => new ReportProjectStateHandler(r.Projects, r.Access, r.Saves, r.Views, _world.Clock)
            .Handle(new ReportProjectStateCommand(project.Id, "InProduction", 1, null), Ct))).IsSuccess.ShouldBeTrue();

        (await AskAsync(project.Id, "chief")).Status.ShouldBe(ResultStatus.Conflict);

        (await AnnouncedAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task AUnitMoveUnderABindingAnnouncesTheProjectsAndRebasesTheBindings()
    {
        var other = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var root = "/11111111111111111111111111111111";
        _world.Units.FindAsync(other, Arg.Any<CancellationToken>()).Returns(new UnitInfo(other, $"{root}/{other:N}", "department"));
        var project = await LegacyProjectAsync();
        await BindAsync(other, "other-news");
        await BindAsync(Politics, "own-video", "post.video");
        var moved = $"{root}/{other:N}/{Politics:N}";

        await using (var db = _world.Db())
        {
            var envelope = new IntegrationEnvelope(Guid.NewGuid(), OrgEvents.UnitMoved, "acme", "unit", Start, "c", "organization",
                System.Text.Json.JsonSerializer.SerializeToElement(
                    new UnitMoved(Politics, Department, Department, other, PathOf(Politics), moved, 2), IntegrationEnvelope.JsonOptions));
            await new UnitMovedHandler(new EfRepository<Proposal>(db), new EfRepository<PostProject>(db),
                    new EfRepository<WorkflowBinding>(db), new WorkloadStore(db),
                    new BindingAnnouncer(NewsRoomContexts.EventsFor(db)), NullLogger<UnitMovedHandler>.Instance)
                .HandleAsync(envelope, Ct);
            await db.SaveChangesAsync(Ct);
        }

        var announced = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectBindingAvailable)).ShouldHaveSingleItem();
        announced.DataAs<ProjectApproved>().SectionPath.ShouldBe(moved);
        (await WorkflowOfAsync(project.Id)).Value.DefinitionId.ShouldBe("other-news");
        await using var after = _world.Db();
        (await after.Bindings.SingleAsync(b => b.Kind == "post.video", Ct)).UnitPath.ShouldBe(moved);
    }

    private Task<Result<RoutingRuleDto>> RuleAsync(string kind, Guid? unit = null, string? tag = null, int order = 0,
        string user = "chief") =>
        AsAsync(user, r => new CreateRoutingRuleHandler(r.Rules, r.ProposalAccess, _world.Units, _world.Clock,
            NullLogger<CreateRoutingRuleHandler>.Instance).Handle(new CreateRoutingRuleCommand(kind, unit, tag, order), Ct));

    private Task<Result<RouteResult>> RouteAsync(string kind, params string[] categories) =>
        AsAsync("elsa", r => new RouteContentHandler(r.Rules, _world.Units, _world.Terms, NullLogger<RouteContentHandler>.Instance)
            .Handle(new RouteContentQuery(kind, categories), Ct));

    private void Tenant(params UnitInfo[] units) =>
        _world.Units.ListAsync(Arg.Any<CancellationToken>()).Returns(units.OrderBy(u => u.Path, StringComparer.Ordinal).ToList());

    [Fact]
    public async Task RoutingTriesTheKindsOwnRulesBeforeTheOnesForEveryKind()
    {
        Tenant(
            new UnitInfo(Politics, PathOf(Politics), "section", ["video"], ["politics"]),
            new UnitInfo(Sport, PathOf(Sport), "section", ["Video"], ["sport"]),
            new UnitInfo(Department, DepartmentPath, "department", [], []));
        (await RouteAsync("block.video")).Value.ShouldBe(new RouteResult(null, null, null));

        var any = (await RuleAsync("*", unit: Department)).Value;
        var tagged = (await RuleAsync("block.video", tag: "video", order: 2)).Value;

        (await RouteAsync("block.video", "sport")).Value.ShouldBe(new RouteResult(Sport, PathOf(Sport), tagged.Id));
        (await RouteAsync("block.video")).Value.UnitId.ShouldBe(Politics);
        // No tagged unit serves it: the rule for every kind takes it.
        (await RouteAsync("block.video", "economy")).Value.ShouldBe(new RouteResult(Department, DepartmentPath, any.Id));
        (await RouteAsync("block.text", "sport")).Value.UnitId.ShouldBe(Department);

        var first = (await RuleAsync("block.video", unit: Politics, order: 1)).Value;
        (await RouteAsync("block.video", "sport")).Value.RuleId.ShouldBe(first.Id);

        // A unit the tenant no longer has is passed over.
        Tenant(new UnitInfo(Sport, PathOf(Sport), "section", ["video"], ["*"]));
        (await RouteAsync("block.video", "economy")).Value.RuleId.ShouldBe(tagged.Id);
        (await RouteAsync("")).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task RoutingRulesNeedATenantWideManagerAndOneTarget()
    {
        _world.Grant("desk", NewsRoomPermissions.Manage, $"unit:{Politics:N}");

        (await RuleAsync("block.video", tag: "video", user: "desk")).Status.ShouldBe(ResultStatus.Forbidden);
        (await RuleAsync("block.video")).Status.ShouldBe(ResultStatus.Invalid);
        (await RuleAsync("block.video", Politics, "video")).Status.ShouldBe(ResultStatus.Invalid);
        (await RuleAsync("block.video", unit: Guid.NewGuid())).Status.ShouldBe(ResultStatus.Invalid);
        var rule = (await RuleAsync("block.video", tag: "video")).Value;
        (await RuleAsync("block.video", tag: "VIDEO")).Status.ShouldBe(ResultStatus.Conflict);
        var second = (await RuleAsync("block.video", unit: Sport)).Value;

        Task<Result<RoutingRuleDto>> Update(int id, int version, string? tag, Guid? unit = null) => AsAsync("chief",
            r => new UpdateRoutingRuleHandler(r.Rules, r.ProposalAccess, _world.Units, _world.Clock,
                NullLogger<UpdateRoutingRuleHandler>.Instance)
                .Handle(new UpdateRoutingRuleCommand(id, version, "block.video", unit, tag, 5), Ct));
        (await Update(second.Id, second.Version, "video")).Status.ShouldBe(ResultStatus.Conflict);
        var changed = (await Update(rule.Id, rule.Version, "film")).Value;
        changed.Order.ShouldBe(5);
        (await Update(rule.Id, rule.Version, "film")).Status.ShouldBe(ResultStatus.Conflict);

        (await AsAsync("chief", r => new DeleteRoutingRuleHandler(r.Rules, r.ProposalAccess)
            .Handle(new DeleteRoutingRuleCommand(rule.Id, changed.Version), Ct))).IsSuccess.ShouldBeTrue();
        (await AsAsync("chief", r => new ListRoutingRulesHandler(r.Rules, r.ProposalAccess).Handle(new ListRoutingRulesQuery(), Ct)))
            .Value.ShouldHaveSingleItem().Id.ShouldBe(second.Id);
    }

    [Fact]
    public async Task SectionsAreSuggestedByTheCategoriesTheyServe()
    {
        var all = Guid.Parse("66666666-6666-6666-6666-666666666666");
        Tenant(
            new UnitInfo(all, $"{DepartmentPath}/{all:N}", "section", [], ["*"], "Anything", "كل شيء"),
            new UnitInfo(Politics, PathOf(Politics), "section", [], ["politics"], "Politics", "سياسة"),
            new UnitInfo(Sport, PathOf(Sport), "section", [], ["politics", "sport"], "Sport", "رياضة"),
            new UnitInfo(Department, DepartmentPath, "department", [], ["politics"]));
        await BindAsync(Politics, "news");

        var found = (await AsAsync("moderator", r => new SuggestSectionsHandler(r.Bindings, _world.Units, _world.Terms,
                Microsoft.Extensions.Options.Options.Create(_world.Options), NullLogger<SuggestSectionsHandler>.Instance)
            .Handle(new SuggestSectionsQuery(["politics", "sport"], "post.news"), Ct))).Value;

        found.Select(s => s.UnitId).ShouldBe([Sport, Politics, all]);
        found[0].Matched.ShouldBe(["politics", "sport"]);
        found[1].HasBinding.ShouldBe(true);
        found[0].HasBinding.ShouldBe(false);
        found[2].ServesEveryCategory.ShouldBeTrue();
        found[2].NameAr.ShouldBe("كل شيء");
    }

    [Fact]
    public async Task ASectionThatListsATermServesTheCategoriesThatPointToIt()
    {
        var terms = Guid.Parse("77777777-7777-7777-7777-777777777777");
        Tenant(
            new UnitInfo(Politics, PathOf(Politics), "section", [], ["politics"], "Politics", "سياسة"),
            new UnitInfo(terms, $"{DepartmentPath}/{terms:N}", "section", ["sports"], ["42"], "Sports", "رياضة"));

        var found = (await AsAsync("moderator", r => new SuggestSectionsHandler(r.Bindings, _world.Units, _world.Terms,
                Microsoft.Extensions.Options.Options.Create(_world.Options), NullLogger<SuggestSectionsHandler>.Instance)
            .Handle(new SuggestSectionsQuery(["daily-42", "politics"], null), Ct))).Value;

        found.Select(s => s.UnitId).ShouldBe([Politics, terms], ignoreOrder: true);
        found.Single(s => s.UnitId == terms).Matched.ShouldBe(["daily-42"]);
        UnitRouting.Choose([Core.RoutingAggregate.RoutingRule.Create("post.news", null, "sports", 0, "chief", DateTimeOffset.UnixEpoch)],
                [.. await _world.Units.ListAsync(Ct)], "post.news", ["weekly-42"], (await _world.Terms.KeysAsync(Ct)))
            .UnitId.ShouldBe(terms);
    }

    [Fact]
    public async Task OrganizationBeingDownIsUnavailable()
    {
        _world.Units.FindAsync(Politics, Arg.Any<CancellationToken>())
            .Returns<UnitInfo?>(_ => throw new UnitLookupUnavailableException("down"));
        (await ResolveAsync(Politics)).Status.ShouldBe(ResultStatus.Unavailable);
        (await BindAsync(Politics, "p")).Status.ShouldBe(ResultStatus.Unavailable);
    }
}
