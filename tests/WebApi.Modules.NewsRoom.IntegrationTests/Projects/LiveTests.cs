using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Live;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>The live boards: what NewsRoom's own committed events send, to which topics, and who may open a board.</summary>
public sealed class LiveTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Notifier : ILiveNotifier
    {
        public List<(string Topic, string Type, string Payload)> Sent { get; } = [];
        public bool Broken { get; set; }

        public Task PublishAsync(string topic, string type, JsonElement? payload = null, long? sequence = null, CancellationToken ct = default)
        {
            if (Broken) throw new InvalidOperationException("no broker");
            Sent.Add((topic, type, payload?.GetRawText() ?? ""));
            return Task.CompletedTask;
        }

        public Task PublishToUnitAsync(string unitPath, string type, JsonElement? payload = null, long? sequence = null,
            CancellationToken ct = default) => throw new NotSupportedException();
    }

    private async Task NudgeAsync(IntegrationEnvelope envelope, ILiveNotifier? notifier)
    {
        await using var db = _world.Db();
        var services = new ServiceCollection();
        if (notifier is not null) services.AddSingleton(notifier);
        await new LiveNudgeHandler(new EfRepository<Proposal>(db), new EfRepository<PostProject>(db), services.BuildServiceProvider(),
            NullLogger<LiveNudgeHandler>.Instance).HandleAsync(envelope, Ct);
    }

    private static string Id(Guid id) => id.ToString("N");

    [Fact]
    public async Task AProjectsChangeReachesTheBoardsOfItsSectionAndOfItsProposalsUnitAndAbove()
    {
        var project = await _world.ProjectAsync();
        var notifier = new Notifier();
        var changed = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).Single();

        await NudgeAsync(changed, notifier);

        var units = new[] { Id(Politics), Id(Department), "11111111111111111111111111111111" };
        notifier.Sent.Select(s => s.Topic).ShouldBe(
            [.. units.SelectMany(u => new[] { $"newsroom:board:{u}", $"unit:{u}" }), $"content:post:{project.PostId}"], ignoreOrder: true);
        notifier.Sent.ShouldAllBe(s => s.Type == NewsRoomLive.ProjectChanged);
        var nudge = JsonSerializer.Deserialize<ProjectNudge>(notifier.Sent[0].Payload, IntegrationEnvelope.JsonOptions);
        nudge.ShouldBe(new ProjectNudge(project.Id, "Approved", project.Version, Politics));
        notifier.Sent[0].Payload.ShouldNotContain("A story");
        NewsRoomLive.BoardTopic(Politics).ShouldBe($"newsroom:board:{Id(Politics)}");
    }

    [Fact]
    public async Task AProjectWithADraftPostAlsoNudgesThePostsTopicWithNoData()
    {
        var project = await _world.ProjectAsync();
        project.PostId.ShouldNotBeNull();
        var notifier = new Notifier();
        var changed = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).Single();

        await NudgeAsync(changed, notifier);

        var post = notifier.Sent.Single(s => s.Topic.StartsWith("content:"));
        post.Topic.ShouldBe(LiveNudgeHandler.PostTopic(project.PostId!.Value));
        post.Type.ShouldBe(NewsRoomLive.ProjectChanged);
        post.Payload.ShouldBe(""); // nothing to see: the studio reads it again through the API
        LiveNudgeHandler.PostTopic(42).ShouldBe("content:post:42");
    }

    [Fact]
    public async Task AProjectWithoutAPostNudgesNoPostTopic()
    {
        var project = await _world.ProjectAsync();
        await using (var db = _world.Db())
        {
            var stored = await db.Projects.SingleAsync(p => p.Id == project.Id, Ct);
            db.Entry(stored).Property(p => p.PostId).CurrentValue = null; // Content has not made the draft yet
            await db.SaveChangesAsync(Ct);
        }
        var notifier = new Notifier();

        await NudgeAsync((await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).Single(), notifier);

        notifier.Sent.ShouldNotContain(s => s.Topic.StartsWith("content:"));
    }

    [Fact]
    public void TheStudiosEventsAreHandled() =>
        LiveNudgeHandler.Patterns.ShouldContain(NewsRoomEventTypes.ProjectReapproved);

    [Fact]
    public async Task AProposalsDecisionReachesItsUnitAndAbove()
    {
        await _world.ProjectAsync();
        var notifier = new Notifier();
        var decided = (await _world.OutboxAsync(NewsRoomEventTypes.ProposalDecided)).Single();

        await NudgeAsync(decided, notifier);

        notifier.Sent.Count.ShouldBe(4);
        notifier.Sent.ShouldAllBe(s => s.Type == NewsRoomLive.ProposalChanged);
        notifier.Sent.ShouldContain(s => s.Topic == $"newsroom:board:{Id(Department)}");
    }

    [Fact]
    public async Task ALiveFailureNeverFailsTheDelivery()
    {
        await _world.ProjectAsync();
        var changed = (await _world.OutboxAsync(NewsRoomEventTypes.ProjectApproved)).Single();

        await NudgeAsync(changed, new Notifier { Broken = true });
        await NudgeAsync(changed, notifier: null);
        await NudgeAsync(changed with { Subject = "project:not-an-id" }, new Notifier());
    }

    [Fact]
    public async Task ABoardOpensWithAGrantOnItsUnitOrOnOneAbove()
    {
        await _world.ProjectAsync();
        await using var db = _world.Db();
        var scopes = new BoardScopes(new EfRepository<Proposal>(db), new EfRepository<PostProject>(db),
            new EfRepository<Core.BindingAggregate.WorkflowBinding>(db));
        var root = "unit:11111111111111111111111111111111";

        // A Section: its path is the project's.
        (await scopes.ScopesAsync(NewsRoomLive.BoardKind, Id(Politics), Ct))
            .ShouldBe([root, $"unit:{Id(Department)}", $"unit:{Id(Politics)}"]);
        (await scopes.ScopesAsync(NewsRoomLive.BoardKind, Id(Department), Ct)).ShouldBe([root, $"unit:{Id(Department)}"]);
        // Nothing stored under it: only a grant on the unit itself.
        var unknown = Guid.NewGuid();
        (await scopes.ScopesAsync(NewsRoomLive.BoardKind, Id(unknown), Ct)).ShouldBe([$"unit:{Id(unknown)}"]);
        (await scopes.ScopesAsync(NewsRoomLive.BoardKind, "11111111", Ct)).ShouldBeEmpty();
        (await scopes.ScopesAsync("post", Id(Politics), Ct)).ShouldBeEmpty();
    }
}
