using System.Text.Json;
using Ardalis.Specification.EntityFrameworkCore;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Testing;

namespace soft.square.net.WebApi.Modules.NewsRoom.MigrationTests;

/// <summary>
/// One engine's migration set against a real database of that engine in Docker:
/// <list type="number">
/// <item>its model snapshot matches the model (no pending model changes; no database needed);</item>
/// <item>every migration applies to an empty database;</item>
/// <item>a proposal with long Arabic values is written, submitted and returned, and each event is in the outbox, longer
/// than the 2000 characters of a default Oracle string;</item>
/// <item>the list queries translate on the engine;</item>
/// <item>every Down runs, and every Up again.</item>
/// </list>
/// Without Docker the database test is skipped.
/// </summary>
public abstract class MigrationHarness
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    protected abstract DatabaseProvider Provider { get; }

    /// <summary>The engine's container (not started).</summary>
    protected abstract IDatabaseContainer CreateContainer();

    /// <summary>A connection string that is never opened (the model check needs none).</summary>
    protected abstract string OfflineConnection { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void TheModelSnapshotMatchesTheModel()
    {
        using var context = Context(OfflineConnection);

        context.Database.HasPendingModelChanges().ShouldBeFalse($"{Provider}: the model has changes no migration has: add one.");
    }

    [Fact]
    public async Task MigratesAndStoresProposalsWithTheirEvents()
    {
        await using var container = await StartAsync();
        var connection = container.GetConnectionString();

        await using (var context = Context(connection))
        {
            var all = context.Database.GetMigrations().ToList();
            all.ShouldNotBeEmpty();
            await context.Database.MigrateAsync(Ct);
            (await context.Database.GetAppliedMigrationsAsync(Ct)).ShouldBe(all);
        }

        // The longest event: a deep unit path, every suggested category and the longest note.
        var units = Enumerable.Range(0, 24).Select(_ => Guid.NewGuid()).ToArray();
        var path = string.Concat(units.Select(u => $"/{u:N}"));
        var categories = Enumerable.Range(0, Proposal.MaxCategories).Select(i => $"{i:00}".PadRight(Proposal.CategoryIdMaxLength, 'c')).ToArray();
        var body = new string('خ', 20_000);
        var values = JsonSerializer.SerializeToElement(new { title = "عنوان القصة", body });
        var note = new string('م', Proposal.NoteMaxLength);

        int id;
        await using (var context = Context(connection))
        {
            var proposal = Proposal.Create("author", units[^1], path, values, categories, Now);
            context.Add(proposal);
            await context.SaveChangesAsync(Ct);
            id = proposal.Id;
        }
        await using (var context = Context(connection))
        {
            var proposal = await context.Proposals.WithSpecification(new ProposalByIdSpec(id)).SingleAsync(Ct);
            proposal.Submit("author", 1, Now);
            await context.SaveChangesAsync(Ct);
        }
        await using (var context = Context(connection))
        {
            var proposal = await context.Proposals.WithSpecification(new ProposalByIdSpec(id)).SingleAsync(Ct);
            proposal.Return("desk", note, Now);
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = Context(connection))
        {
            var proposal = await context.Proposals.AsNoTracking().SingleAsync(Ct);
            proposal.Title.ShouldBe("عنوان القصة");
            JsonDocument.Parse(proposal.ValuesJson).RootElement.GetProperty("body").GetString().ShouldBe(body);
            proposal.SuggestedCategories.ShouldBe(categories);
            proposal.UnitPath.ShouldBe(path);
            proposal.DecisionNote.ShouldBe(note);
            proposal.State.ShouldBe(ProposalState.Returned);
            proposal.Version.ShouldBe(3);
            proposal.SubmittedAt.ShouldBe(Now);

            var outbox = await context.Set<OutboxMessage>().AsNoTracking().ToListAsync(Ct);
            outbox.Count.ShouldBe(2);
            var decided = outbox.Single(m => m.Type == NewsRoomEventTypes.ProposalDecided);
            decided.Envelope.Length.ShouldBeGreaterThan(2000);
            IntegrationEnvelope.Parse(decided.Envelope).DataAs<ProposalDecided>().Note.ShouldBe(note);
            (await context.Set<InboxMessage>().CountAsync(Ct)).ShouldBe(0);

            // The list queries translate: an author's page and count, the queue within units, a unit subtree.
            var mine = new MyProposalsSpec("author", ProposalState.Returned, 1, 10);
            (await context.Proposals.WithSpecification(mine).ToListAsync(Ct)).ShouldHaveSingleItem();
            (await context.Proposals.WithSpecification(mine).CountAsync(Ct)).ShouldBe(1);
            async Task<int> Queue(IReadOnlyList<string>? allowed, Guid? under = null) =>
                (await context.Proposals.WithSpecification(new ProposalQueueSpec(ProposalState.Returned, allowed,
                    under is { } u ? $"{u:N}" : null, 1, 10)).ToListAsync(Ct)).Count;
            (await Queue(null)).ShouldBe(1);
            (await Queue([$"{Guid.NewGuid():N}", $"{units[3]:N}"], units[^1])).ShouldBe(1);
            (await Queue([$"{Guid.NewGuid():N}"])).ShouldBe(0);
            (await Queue([])).ShouldBe(0);
            (await context.Proposals.WithSpecification(new ProposalsInUnitTreeSpec($"/{units[0]:N}")).ToListAsync(Ct)).ShouldHaveSingleItem();
        }

        await using (var context = Context(connection))
        {
            await context.GetService<IMigrator>().MigrateAsync(Migration.InitialDatabase, Ct);
            (await context.Database.GetAppliedMigrationsAsync(Ct)).ShouldBeEmpty();
            await context.Database.MigrateAsync(Ct);
            (await context.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
        }
    }

    private async Task<IDatabaseContainer> StartAsync()
    {
        IDatabaseContainer container;
        try
        {
            container = CreateContainer();
            await container.StartAsync(Ct);
        }
        catch (Exception e) when (e is DockerUnavailableException || e.InnerException is DockerUnavailableException)
        {
            Assert.Skip($"{Provider}: Docker is not available ({e.Message}).");
            throw; // not reached
        }
        return container;
    }

    /// <summary>A context on <paramref name="connection"/> with this engine's migration set, as the platform builds it.</summary>
    private NewsRoomDbContext Context(string connection)
    {
        var options = new DbContextOptionsBuilder<NewsRoomDbContext>();
        DatabaseProviderAdapter.For(Provider).Use(options, connection, "newsroom_tests");
        options.ReplaceService<IMigrationsAssembly, ProviderMigrationsAssembly>();
        return NewsRoomContexts.Create(options, "acme");
    }
}
