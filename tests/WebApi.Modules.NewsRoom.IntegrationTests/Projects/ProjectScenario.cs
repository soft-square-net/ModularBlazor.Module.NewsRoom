using System.Text.Json;
using Ardalis.Result;
using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;
using soft.square.net.WebApi.Modules.NewsRoom.Core.RoutingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Testing;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>
/// The project use cases as the module runs them: each <see cref="RequestAsync{T}"/> has its own DbContext with the
/// platform's repository and outbox. Only the other modules (Content, DynamicFields, Organization, the grants) are faked.
/// </summary>
public sealed class ProjectScenario : IDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    public static readonly Guid Department = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid Politics = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid Sport = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly string DepartmentPath = $"/11111111111111111111111111111111/{Department:N}";

    private readonly NewsRoomDatabase _database = new();
    private readonly Dictionary<(string User, string Permission), List<string>> _grants = [];

    public MovableClock Clock { get; } = new(Start);
    public FakeContent Content { get; }
    public FakeKinds Kinds { get; } = new();
    public IUnitLookup Units { get; } = Substitute.For<IUnitLookup>();
    /// <summary>Content's categories and their Taxonomies terms, from <see cref="Content"/>.</summary>
    public soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing.CategoryTerms Terms =>
        new(Content, NullLogger<soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing.CategoryTerms>.Instance);
    public NewsRoomOptions Options { get; } = new();
    public string User { get; set; } = "moderator";

    public ProjectScenario()
    {
        Content = new FakeContent(this);
        Section(Politics);
        Section(Sport);
        Units.FindAsync(Department, Arg.Any<CancellationToken>()).Returns(new UnitInfo(Department, DepartmentPath, "department"));
        Grant("moderator", NewsRoomPermissions.Moderate);
        Grant("second", NewsRoomPermissions.Moderate);
        Grant("elsa", NewsRoomPermissions.Workflow);
    }

    public static string PathOf(Guid section) => $"{DepartmentPath}/{section:N}";

    private void Section(Guid id) =>
        Units.FindAsync(id, Arg.Any<CancellationToken>()).Returns(new UnitInfo(id, PathOf(id), "section"));

    public void Grant(string user, string permission, string scope = "tenant")
    {
        if (!_grants.TryGetValue((user, permission), out var held)) _grants[(user, permission)] = held = [];
        held.Add(scope);
    }

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public NewsRoomDbContext Db() => _database.For("acme");

    /// <summary>What one request gets.</summary>
    public sealed class Request(ProjectScenario world, NewsRoomDbContext db)
    {
        public NewsRoomDbContext Db { get; } = db;
        public EfRepository<Proposal> Proposals => new(Db);
        public EfRepository<PostProject> Projects => new(Db);
        public IProjectSaves Saves => new ProjectSaves(Db);
        public ProposalAccess ProposalAccess => new(world.Scopes(), world.Units, NullLogger<ProposalAccess>.Instance);
        public ProjectAccess Access => new(ProposalAccess);
        public EfRepository<WorkflowBinding> Bindings => new(Db);
        public EfRepository<RoutingRule> Rules => new(Db);
        public ProjectViews Views => new(Bindings);
        public EfRepository<PostWorkflow> PostWorkflows => new(Db);
        public PostWorkflowAccess WorkflowAccess => new(world.Scopes());
        public PostWorkflowChoices WorkflowChoices => new(PostWorkflows);
        public BindingAnnouncer Announcer => new(NewsRoomContexts.EventsFor(Db));
        public WorkloadStore Workload => new(Db);

        public ProjectChoices Choices => new(world.Kinds, world.Content, world.Units,
            Microsoft.Extensions.Options.Options.Create(world.Options), NullLogger<ProjectChoices>.Instance);

        public DraftPosts Drafts => new(Projects, Proposals, Saves, world.Content, world.Kinds,
            Microsoft.Extensions.Options.Options.Create(world.Options), world.Clock, NullLogger<DraftPosts>.Instance);
    }

    private IAccessScopes Scopes()
    {
        var user = User;
        var scopes = Substitute.For<IAccessScopes>();
        scopes.UserId.Returns(user);
        scopes.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => _grants.TryGetValue((user, call.ArgAt<string>(0)), out var held)
                             && held.Any(s => s == "tenant" || call.ArgAt<IReadOnlyCollection<string>>(1).Contains(s)));
        scopes.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => _grants.TryGetValue((user, call.ArgAt<string>(0)), out var held) ? held : new List<string>());
        return scopes;
    }

    public async Task<T> RequestAsync<T>(Func<Request, ValueTask<T>> run)
    {
        await using var db = Db();
        return await run(new Request(this, db));
    }

    /// <summary>A submitted proposal of <c>author</c> in the Department.</summary>
    public async Task<(int Id, int Version)> SubmittedAsync(string values = """{ "title": "A story", "body": "Words" }""")
    {
        await using var db = Db();
        var proposal = Proposal.Create("author", Department, DepartmentPath, JsonDocument.Parse(values).RootElement.Clone(),
            ["politics"], Clock.GetUtcNow());
        proposal.Submit("author", 1, Clock.GetUtcNow());
        db.Add(proposal);
        await db.SaveChangesAsync(Ct);
        return (proposal.Id, proposal.Version);
    }

    public static ApprovalLine Line(Guid section, params string[] categories) =>
        new("post.news", section, categories.Length == 0 ? null : categories);

    public Task<Result<ApprovalDto>> ApproveAsync((int Id, int Version) proposal, params ApprovalLine[] lines) =>
        RequestAsync(r => new ApproveProposalHandler(r.Proposals, r.Projects, r.ProposalAccess, r.Choices, r.WorkflowChoices,
                r.Drafts, r.Views, Microsoft.Extensions.Options.Options.Create(Options), Clock)
            .Handle(new ApproveProposalCommand(proposal.Id, proposal.Version, "Go", lines), Ct));

    /// <summary>A project in Politics with its draft post.</summary>
    public async Task<ProjectDto> ProjectAsync()
    {
        var result = await ApproveAsync(await SubmittedAsync(), Line(Politics));
        result.IsSuccess.ShouldBeTrue();
        return result.Value.Projects.Single();
    }

    /// <summary>Turns a pending claim into one saved before requests had an idempotency key: Content knows none.</summary>
    public async Task MadeBeforeKeysAsync(Guid id)
    {
        await using var db = Db();
        var project = await db.Projects.SingleAsync(p => p.Id == id, Ct);
        db.Entry(project).Property(p => p.DraftKeyed).CurrentValue = false;
        await db.SaveChangesAsync(Ct);
        Content.ByKey.Clear();
    }

    /// <summary>
    /// Turns a project into one approved before workflows were chosen: no press, no workflow, no end time. Its unit's
    /// binding says what runs for it.
    /// </summary>
    public async Task MadeBeforeChoiceAsync(Guid id)
    {
        await using var db = Db();
        var project = await db.Projects.SingleAsync(p => p.Id == id, Ct);
        db.Entry(project).Property(p => p.PressId).CurrentValue = null;
        db.Entry(project).Property(p => p.EndsAt).CurrentValue = null;
        await db.SaveChangesAsync(Ct);
    }

    public Task<Result<ProjectDto>> DraftAsync(Guid id, int version, bool abandon = false) =>
        RequestAsync(r => new DraftProjectPostHandler(r.Projects, r.Access, r.Drafts, r.Views)
            .Handle(new DraftProjectPostCommand(id, version, abandon), Ct));

    public async Task<Result<ProjectDto>> ReportAsync(Guid id, string state, int? approval = 1, string? reason = null, string user = "elsa")
    {
        var before = User;
        User = user;
        try
        {
            return await RequestAsync(r => new ReportProjectStateHandler(r.Projects, r.Access, r.Saves, r.Views, Clock)
                .Handle(new ReportProjectStateCommand(id, state, approval, reason), Ct));
        }
        finally { User = before; }
    }

    public Task<Result<ProjectDto>> FixAsync(Guid id, int version, Guid? section = null, string[]? categories = null, string? kind = null,
        int? workflow = null) =>
        RequestAsync(r => new FixProjectHandler(r.Projects, r.Access, r.Choices, r.WorkflowChoices, Content, r.Saves, r.Views, Clock,
                NullLogger<FixProjectHandler>.Instance)
            .Handle(new FixProjectCommand(id, version, kind, section, categories, null, workflow), Ct));

    public Task<Result<ProjectDto>> KillAsync(Guid id, int version, string? reason = "Overtaken") =>
        RequestAsync(r => new KillProjectHandler(r.Projects, r.Access, r.Views, Clock).Handle(new KillProjectCommand(id, version, reason), Ct));

    public async Task<ProjectDto> ReadAsync(Guid id)
    {
        await using var db = Db();
        return ProjectDto.From(await db.Projects.AsNoTracking().SingleAsync(p => p.Id == id, Ct));
    }

    public async Task<List<IntegrationEnvelope>> OutboxAsync()
    {
        await using var db = Db();
        var messages = await db.Set<OutboxMessage>().AsNoTracking().ToListAsync(Ct);
        return [.. messages.Select(m => IntegrationEnvelope.Parse(m.Envelope))];
    }

    public async Task<List<IntegrationEnvelope>> OutboxAsync(string type) => [.. (await OutboxAsync()).Where(e => e.Type == type)];

    /// <summary>Runs an inbox handler as the platform does: the handler never saves, the inbox does.</summary>
    public async Task DeliverAsync(Func<IReadRepository<PostProject>, IIntegrationEventHandler> handler, string type, object data)
    {
        await using var db = Db();
        var envelope = new IntegrationEnvelope(Guid.NewGuid(), type, "acme", "post", Clock.GetUtcNow(), "c", "content",
            JsonSerializer.SerializeToElement(data, IntegrationEnvelope.JsonOptions));
        await handler(new EfRepository<PostProject>(db)).HandleAsync(envelope, Ct);
        await db.SaveChangesAsync(Ct);
    }
}

/// <summary>A clock that stands still until a test moves it.</summary>
public sealed class MovableClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    public void Advance(TimeSpan by) => _now += by;
    public override DateTimeOffset GetUtcNow() => _now;
}

/// <summary>How the next create call of <see cref="FakeContent"/> ends.</summary>
public enum Create
{
    Works,
    /// <summary>403, as from the check in front of Content or its author check.</summary>
    Refused,
    /// <summary>409 from Content's own checks, which come after it looked the key up.</summary>
    Conflict,
    /// <summary>The post is made, but the answer is lost.</summary>
    AnswerLost,
    /// <summary>No answer, and no post.</summary>
    Down
}

/// <summary>Content in memory: posts owned by whoever asked, as Content does it.</summary>
public sealed class FakeContent(ProjectScenario world) : IContentPosts
{
    public List<ContentPost> Posts { get; } = [];
    public List<NewDraft> Asked { get; } = [];
    /// <summary>The idempotency key of each request in <see cref="Asked"/>.</summary>
    public List<string> Keys { get; } = [];
    /// <summary>The key each post was made with. A post made by an older NewsRoom has none.</summary>
    public Dictionary<string, ContentPost> ByKey { get; } = new(StringComparer.Ordinal);
    public int Searches { get; private set; }
    public Queue<Create> Next { get; } = new();
    public int? CategoryRefusal { get; set; }
    /// <summary>When set, every create call answers with this post.</summary>
    public ContentPost? AlwaysAnswer { get; set; }
    public List<(int PostId, IReadOnlyList<string> Categories)> CategoriesSet { get; } = [];
    public Func<Task>? WhileChecking { get; set; }
    /// <summary>Content's processing time, by press and Section; else <see cref="Minutes"/>.</summary>
    public Dictionary<(string Press, Guid Section), int> Times { get; } = [];
    public int Minutes { get; set; } = 240;
    public bool TimesDown { get; set; }
    public List<(string Press, Guid Section)> TimesAsked { get; } = [];

    public Task<int> ProcessingMinutesAsync(string pressId, Guid sectionId, CancellationToken ct)
    {
        TimesAsked.Add((pressId, sectionId));
        return TimesDown
            ? throw new ContentUnavailableException("timed out")
            : Task.FromResult(Times.GetValueOrDefault((pressId, sectionId), Minutes));
    }

    public async Task<IReadOnlyList<ContentCategory>> CategoriesAsync(CancellationToken ct)
    {
        if (WhileChecking is { } run) await run();
        return
        [
            new("politics", "daily"), new("economy", "daily"), new("sport", "daily"), new("other-press", "weekly"),
            // Categories that point to Taxonomies terms, as Organization's Sections list them: one term in two presses.
            new("daily-42", "daily", 42), new("weekly-42", "weekly", 42)
        ];
    }

    /// <summary>As Content does it: a known key answers with its post, to the user who made it only.</summary>
    public Task<ContentPost> CreateAsync(NewDraft draft, string idempotencyKey, CancellationToken ct)
    {
        if (AlwaysAnswer is { } same) return Task.FromResult(same);
        Asked.Add(draft);
        Keys.Add(idempotencyKey);
        var how = Next.TryDequeue(out var next) ? next : Create.Works;
        if (how == Create.Refused) throw new ContentRefusedException(403, "You are not an author there.");
        if (how == Create.Down) throw new ContentUnavailableException("timed out");
        if (!ByKey.TryGetValue(idempotencyKey, out var post))
        {
            if (how == Create.Conflict) throw new ContentRefusedException(409, "Unknown category.");
            var id = Posts.Count + 100;
            post = new ContentPost(id, $"pub-{id}", draft.PostKind, draft.Title, world.User, "Draft", 1, world.Clock.GetUtcNow(),
                draft.Categories);
            Posts.Add(post);
            ByKey[idempotencyKey] = post;
        }
        else if (post.OwnerId != world.User)
        {
            throw new ContentRefusedException(409, "Another user already created a post with this idempotency key.");
        }
        return how == Create.AnswerLost ? throw new ContentUnavailableException("the answer was lost") : Task.FromResult(post);
    }

    public Task<ContentPost?> FindAsync(int postId, CancellationToken ct) => Task.FromResult(Posts.FirstOrDefault(p => p.Id == postId));

    public Task<IReadOnlyList<int>> MyDraftsAsync(string postKind, string primaryCategoryId, string title, CancellationToken ct)
    {
        Searches++;
        return Task.FromResult<IReadOnlyList<int>>(
        [
            .. Posts.Where(p => p.OwnerId == world.User && p.PostKind == postKind && p.Categories[0] == primaryCategoryId
                                && p.Title == title && p.State == "Draft").Select(p => p.Id)
        ]);
    }

    public Task SetCategoriesAsync(int postId, int version, IReadOnlyList<string> categories, CancellationToken ct)
    {
        if (CategoryRefusal is { } status) throw new ContentRefusedException(status, "The post's unit does not serve them.");
        CategoriesSet.Add((postId, categories));
        return Task.CompletedTask;
    }
}

public sealed class FakeKinds : IPostKinds
{
    public bool Down { get; set; }
    /// <summary>Answers, with no post kind published.</summary>
    public bool None { get; set; }

    public Task<IReadOnlyList<PostKindInfo>> ListAsync(CancellationToken ct) =>
        Down
            ? throw new PostKindsUnavailableException("down")
            : Task.FromResult<IReadOnlyList<PostKindInfo>>(None ? [] : [new("post.news", 3), new("post.video", 1)]);

    public Task<IReadOnlyDictionary<string, string>> ValuesAsync(string key, int version, CancellationToken ct) =>
        Down
            ? throw new PostKindsUnavailableException("down")
            : Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["headline"] = "Text" });
}
