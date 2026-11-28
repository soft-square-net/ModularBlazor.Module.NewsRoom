using System.Text.Json;
using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Data;

/// <summary>The mappings, the specifications and the outbox, through the real DbContext.</summary>
public sealed class ProposalPersistenceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Root = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid News = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Sport = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly NewsRoomDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string PathOf(Guid unit) => $"/{Root:N}/{unit:N}";

    private static Proposal NewProposal(Guid unit, string title = "A story", string author = "author") =>
        Proposal.Create(author, unit, PathOf(unit), JsonDocument.Parse($$"""{ "title": "{{title}}" }""").RootElement.Clone(),
            ["politics", "economy"], Now);

    private async Task<Proposal> AddAsync(Proposal proposal, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        context.Add(proposal);
        await context.SaveChangesAsync(Ct);
        return proposal;
    }

    private static async Task<Proposal> LoadAsync(NewsRoomDbContext context, int id) =>
        await context.Proposals.WithSpecification(new ProposalByIdSpec(id)).SingleAsync(Ct);

    private async Task<List<OutboxMessage>> OutboxAsync()
    {
        await using var context = _database.For("acme");
        var messages = await context.Set<OutboxMessage>().ToListAsync(Ct);
        return [.. messages.OrderBy(m => IntegrationEnvelope.Parse(m.Envelope).DataAs<JsonElement>().GetProperty("version").GetInt32())];
    }

    [Fact]
    public async Task AProposalRoundTrips()
    {
        var saved = await AddAsync(NewProposal(News));

        await using var context = _database.For("acme");
        var proposal = await LoadAsync(context, saved.Id);
        proposal.TenantId.ShouldBe("acme");
        proposal.Title.ShouldBe("A story");
        proposal.SuggestedCategories.ShouldBe(["politics", "economy"]);
        JsonDocument.Parse(proposal.ValuesJson).RootElement.GetProperty("title").GetString().ShouldBe("A story");
        proposal.State.ShouldBe(ProposalState.Draft);
    }

    [Fact]
    public async Task EachSubmissionAndDecisionIsInTheOutboxOfItsSave()
    {
        var saved = await AddAsync(NewProposal(News));
        (await OutboxAsync()).ShouldBeEmpty(); // creating a draft publishes nothing

        await using (var context = _database.For("acme"))
        {
            (await LoadAsync(context, saved.Id)).Submit("author", 4, Now);
            await context.SaveChangesAsync(Ct);
        }
        await using (var context = _database.For("acme"))
        {
            (await LoadAsync(context, saved.Id)).Return("desk", "More detail", Now);
            await context.SaveChangesAsync(Ct);
        }

        var messages = await OutboxAsync();
        messages.Select(m => m.Type).ShouldBe([NewsRoomEventTypes.ProposalSubmitted, NewsRoomEventTypes.ProposalDecided]);

        var envelope = IntegrationEnvelope.Parse(messages[0].Envelope);
        envelope.Source.ShouldBe("newsroom");
        envelope.TenantId.ShouldBe("acme");
        envelope.Subject.ShouldBe($"proposal:{saved.Id}");
        envelope.UnitPath.ShouldBe(PathOf(News));
        var submitted = envelope.DataAs<ProposalSubmitted>();
        submitted.ProposalId.ShouldBe(saved.Id);
        submitted.UnitId.ShouldBe(News);
        submitted.FormVersion.ShouldBe(4);
        submitted.SuggestedCategories.ShouldBe(["politics", "economy"]);
        submitted.Resubmitted.ShouldBeFalse();

        var decided = IntegrationEnvelope.Parse(messages[1].Envelope).DataAs<ProposalDecided>();
        decided.Decision.ShouldBe(ProposalDecisions.Returned);
        decided.Note.ShouldBe("More detail");
        decided.DecidedBy.ShouldBe("desk");
        decided.Version.ShouldBe(submitted.Version + 1);
    }

    [Fact]
    public async Task AChangeThatLosesTheRacePublishesNothing()
    {
        var saved = await AddAsync(NewProposal(News));
        await using var first = _database.For("acme");
        await using var second = _database.For("acme");
        var mine = await LoadAsync(first, saved.Id);
        var theirs = await LoadAsync(second, saved.Id);

        theirs.Submit("author", 1, Now);
        await second.SaveChangesAsync(Ct);
        mine.Submit("author", 1, Now);
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => first.SaveChangesAsync(Ct));

        (await OutboxAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task TheQueueShowsOnlyTheModeratedUnitsAndNeverDrafts()
    {
        var news = NewProposal(News, "news");
        news.Submit("author", 1, Now);
        var sport = NewProposal(Sport, "sport");
        sport.Submit("author", 1, Now);
        await AddAsync(news);
        await AddAsync(sport);
        await AddAsync(NewProposal(News, "draft"));

        await using var context = _database.For("acme");
        async Task<string?[]> Titles(IReadOnlyList<string>? allowed, string? under = null, ProposalState state = ProposalState.Submitted) =>
            [.. (await context.Proposals.WithSpecification(new ProposalQueueSpec(state, allowed, under, 1, 20)).ToListAsync(Ct))
                .Select(p => p.Title)];

        (await Titles(null)).ShouldBe(["news", "sport"]);
        (await Titles([$"{News:N}"])).ShouldBe(["news"]);
        (await Titles([$"{News:N}", $"{Sport:N}"])).ShouldBe(["news", "sport"]);
        (await Titles([$"{Root:N}"])).ShouldBe(["news", "sport"]);
        (await Titles([])).ShouldBeEmpty();
        (await Titles(null, $"{Sport:N}")).ShouldBe(["sport"]);
        (await Titles([$"{News:N}"], $"{Sport:N}")).ShouldBeEmpty();
        (await Titles(null, state: ProposalState.Draft)).ShouldBeEmpty();
    }

    [Fact]
    public async Task MineListsOnlyTheAuthorsInTheTenant()
    {
        await AddAsync(NewProposal(News, "first"));
        await AddAsync(NewProposal(News, "second"));
        await AddAsync(NewProposal(News, "someone else's", "other"));
        await AddAsync(NewProposal(News, "another tenant's"), "globex");

        await using var context = _database.For("acme");
        var spec = new MyProposalsSpec("author", null, 1, 1);
        (await context.Proposals.WithSpecification(spec).ToListAsync(Ct)).ShouldHaveSingleItem().Title.ShouldBe("second");
        (await context.Proposals.WithSpecification(new MyProposalsSpec("author", null, 1, 20)).CountAsync(Ct)).ShouldBe(2);
    }

    [Fact]
    public async Task AUnitMoveRebasesTheProposalsBelowIt()
    {
        var moved = await AddAsync(NewProposal(News));
        var stays = await AddAsync(NewProposal(Sport));
        var newPath = $"/{Root:N}/{Sport:N}/{News:N}";

        await using (var context = _database.For("acme"))
        {
            // The handler never saves: the platform's inbox does, which this stands in for.
            var repository = Substitute.For<IReadRepository<Proposal>>();
            repository.ListAsync(Arg.Any<ProposalsInUnitTreeSpec>(), Arg.Any<CancellationToken>())
                .Returns(call => context.Proposals.WithSpecification(call.Arg<ProposalsInUnitTreeSpec>()).ToListAsync(Ct));
            var envelope = new IntegrationEnvelope(Guid.NewGuid(), OrgEvents.UnitMoved, "acme", "unit", Now, "c", "organization",
                JsonSerializer.SerializeToElement(new UnitMoved(News, Root, Root, Sport, PathOf(News), newPath, 2), IntegrationEnvelope.JsonOptions));

            await new UnitMovedHandler(repository, new EfRepository<PostProject>(context),
                    new EfRepository<Core.BindingAggregate.WorkflowBinding>(context), new Infrastructure.Data.WorkloadStore(context),
                    new UseCases.Bindings.BindingAnnouncer(Testing.NewsRoomContexts.EventsFor(context)),
                    NullLogger<UnitMovedHandler>.Instance)
                .HandleAsync(envelope, Ct);
            await context.SaveChangesAsync(Ct);
        }

        await using var after = _database.For("acme");
        (await LoadAsync(after, moved.Id)).UnitPath.ShouldBe(newPath);
        (await LoadAsync(after, stays.Id)).UnitPath.ShouldBe(PathOf(Sport));
        (await OutboxAsync()).ShouldBeEmpty();
    }
}
