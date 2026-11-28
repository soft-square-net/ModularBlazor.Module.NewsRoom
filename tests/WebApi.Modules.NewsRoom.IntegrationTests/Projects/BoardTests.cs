using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>What the boards read from the list APIs, and what "My work" is told about a project.</summary>
public sealed class BoardTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<ProposalPage> QueueAsync(string state, bool recentFirst, string user = "moderator", int pageSize = 20)
    {
        _world.User = user;
        return (await _world.RequestAsync(r => new ListProposalQueueHandler(r.Proposals, r.ProposalAccess,
                Microsoft.Extensions.Options.Options.Create(_world.Options))
            .Handle(new ListProposalQueueQuery(state, null, 1, pageSize, recentFirst), Ct))).Value;
    }

    private async Task<ProjectPage> ProjectsAsync(bool recentFirst, string? state = null, string user = "moderator", int pageSize = 20)
    {
        _world.User = user;
        return (await _world.RequestAsync(r => new ListProjectsHandler(r.Projects, r.Access, r.Views,
                Microsoft.Extensions.Options.Options.Create(_world.Options))
            .Handle(new ListProjectsQuery(state, null, null, null, 1, pageSize, recentFirst), Ct))).Value;
    }

    private async Task ReturnAsync(int id)
    {
        await using var db = _world.Db();
        var proposal = await db.Proposals.FindAsync([id], Ct);
        proposal!.Return("moderator", "Add a source.", _world.Clock.GetUtcNow());
        await db.SaveChangesAsync(Ct);
    }

    private async Task KillAsync(Guid id)
    {
        _world.User = "moderator";
        var read = await _world.ReadAsync(id);
        (await _world.KillAsync(id, read.Version)).IsSuccess.ShouldBeTrue();
    }

    private void Later() => _world.Clock.Advance(TimeSpan.FromMinutes(1));

    [Fact]
    public async Task ADecidedColumnShowsWhatChangedLastFirst()
    {
        var first = (await _world.SubmittedAsync()).Id;
        var second = (await _world.SubmittedAsync()).Id;
        Later();
        await ReturnAsync(second);
        Later();
        await ReturnAsync(first); // the older proposal, returned last

        (await QueueAsync("Returned", recentFirst: false)).Items.Select(p => p.Id).ShouldBe([first, second]);
        (await QueueAsync("Returned", recentFirst: true)).Items.Select(p => p.Id).ShouldBe([first, second]);

        Later();
        var third = (await _world.SubmittedAsync()).Id;
        Later();
        await ReturnAsync(third);

        (await QueueAsync("Returned", recentFirst: false)).Items.Select(p => p.Id).ShouldBe([first, second, third]);
        var newest = await QueueAsync("Returned", recentFirst: true, pageSize: 1);
        newest.Items.Single().Id.ShouldBe(third);
        newest.Total.ShouldBe(3);
    }

    [Fact]
    public async Task AFinishedProjectColumnShowsWhatChangedLastFirst()
    {
        var older = (await _world.ProjectAsync()).Id;
        Later();
        var newer = (await _world.ProjectAsync()).Id;
        Later();
        await KillAsync(newer);
        Later();
        await KillAsync(older);

        (await ProjectsAsync(recentFirst: false, "Killed")).Items.Select(p => p.Id).ShouldBe([newer, older]);
        var recent = await ProjectsAsync(recentFirst: true, "Killed", pageSize: 1);
        recent.Items.Single().Id.ShouldBe(older);
        recent.Total.ShouldBe(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOrderDoesNotChangeWhoSeesWhat(bool recentFirst)
    {
        await _world.ProjectAsync();
        await _world.SubmittedAsync();
        _world.Grant("sports", NewsRoomPermissions.Projects, $"unit:{Sport:N}");
        _world.Grant("sports", NewsRoomPermissions.Moderate, $"unit:{Sport:N}");

        (await ProjectsAsync(recentFirst, user: "sports")).Total.ShouldBe(0);
        (await QueueAsync("Submitted", recentFirst, user: "sports")).Total.ShouldBe(0);
        (await QueueAsync("Approved", recentFirst, user: "nobody")).Total.ShouldBe(0);
        (await ProjectsAsync(recentFirst, user: "author")).Total.ShouldBe(1);
        (await QueueAsync("Submitted", recentFirst)).Total.ShouldBe(1);
    }

    [Fact]
    public async Task ADraftIsInNoColumn()
    {
        var result = await _world.RequestAsync(r => new ListProposalQueueHandler(r.Proposals, r.ProposalAccess,
                Microsoft.Extensions.Options.Options.Create(_world.Options))
            .Handle(new ListProposalQueueQuery("Draft", RecentFirst: true), Ct));

        result.Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);
    }

    [Fact]
    public void MyWorkKnowsAProjectsPageAndWhichStatesAreClosed()
    {
        var type = ProjectWorkItem.Type;

        type.Type.ShouldBe(NewsRoomWorkItems.Project);
        WorkItemTypeDefinition.IsValidPagePattern(type.PagePattern!).ShouldBeTrue();
        var id = Guid.NewGuid();
        type.PageOf(id.ToString("D")).ShouldBe($"newsroom/projects/{id:D}");
        // Exactly the states a project never leaves.
        type.ClosedStates.ShouldBe([nameof(ProjectState.Published), nameof(ProjectState.Killed)], ignoreOrder: true);
    }

    [Fact]
    public async Task EveryWorkItemEventIsOfTheDeclaredTypeAndCarriesTheProjectsVersion()
    {
        var project = await _world.ProjectAsync();
        Later();
        await KillAsync(project.Id);

        var assigned = (await _world.OutboxAsync(NewsRoomEventTypes.WorkItemAssigned)).Single().DataAs<WorkItemAssigned>().Item;
        var changed = (await _world.OutboxAsync(NewsRoomEventTypes.WorkItemStateChanged)).Single().DataAs<WorkItemStateChanged>().Item;
        foreach (var item in new[] { assigned, changed })
        {
            item.Ref.Module.ShouldBe("newsroom");
            item.Ref.Type.ShouldBe(ProjectWorkItem.Type.Type);
        }

        assigned.Sequence.ShouldBe(1);
        changed.Sequence.ShouldBe((await _world.ReadAsync(project.Id)).Version);
        changed.Sequence!.Value.ShouldBeGreaterThan(assigned.Sequence!.Value);
        ProjectWorkItem.Type.ClosedStates.ShouldContain(changed.State);
    }
}
