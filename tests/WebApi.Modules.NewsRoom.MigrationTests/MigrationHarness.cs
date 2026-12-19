using System.Text.Json;
using Ardalis.Specification;
using Ardalis.Specification.EntityFrameworkCore;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.Shifts.Contracts;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.RoutingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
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
/// <item>an approval, its post projects and their events are one save; a project round-trips with its longest values, keeps
/// its concurrency token, and every project query translates;</item>
/// <item>bindings, routing rules and the workload read model round-trip with their longest values, their queries translate
/// and their unique indexes hold;</item>
/// <item>listed workflows round-trip with their longest values, and a post and a default are each unique;</item>
/// <item>upgrading data from before the workflow list keys each project's post and converts the post bindings into
/// entries that wait for a check;</item>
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

        await ProjectsAsync(connection, id, units, path, categories, note);
        await BindingsAndRulesAsync(connection, units, path);
        await WorkloadAsync(connection, units, path);
        await PostWorkflowsAsync(connection, id, units, path);
        await UpgradeToPostWorkflowsAsync(connection, id, units, path);

        await using (var context = Context(connection))
        {
            await context.GetService<IMigrator>().MigrateAsync(Migration.InitialDatabase, Ct);
            (await context.Database.GetAppliedMigrationsAsync(Ct)).ShouldBeEmpty();
            await context.Database.MigrateAsync(Ct);
            (await context.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
        }
    }

    private async Task PostWorkflowsAsync(string connection, int proposalId, Guid[] units, string path)
    {
        // A binding's kind may be longer than a project's, so an entry's may too.
        var longKind = new string('l', PostWorkflow.PostKindMaxLength);
        var kind = new string('w', PostProject.PostKindMaxLength);
        var press = new string('p', PostWorkflow.PressIdMaxLength);
        var definition = new string('d', PostWorkflow.DefinitionIdMaxLength);
        var name = new string('م', PostWorkflow.NameMaxLength);
        var ends = Now.AddDays(2);
        Guid planned;

        await using (var context = Context(connection))
        {
            var entry = PostWorkflow.Create(kind, press, definition, 7, name, name, "desk", Now);
            entry.MakeDefault("acme", "desk", Now);
            var system = PostWorkflow.Create(kind, null, definition, 7, name, null, "desk", Now);
            system.MakeDefault("acme", "desk", Now);
            context.Add(PostWorkflow.Create(longKind, press, definition, 1, name, null, "desk", Now));
            context.AddRange(entry, system);
            await context.SaveChangesAsync(Ct);

            var proposal = await context.Proposals.WithSpecification(new ProposalByIdSpec(proposalId)).SingleAsync(Ct);
            var project = PostProject.Approve(proposal, kind, units[^1], path, ["politics"], "desk", null, Now,
                new ProjectPlan(press, new ChosenWorkflow(entry.Id, definition, 7, name, name, false), ends));
            context.Add(project);
            await context.SaveChangesAsync(Ct);
            planned = project.Id;
        }
        await using (var context = Context(connection))
        {
            var project = await context.Projects.AsNoTracking().SingleAsync(p => p.Id == planned, Ct);
            project.PressId.ShouldBe(press);
            project.WorkflowDefinitionId.ShouldBe(definition);
            project.WorkflowDefinitionVersion.ShouldBe(7);
            project.WorkflowName.ShouldBe(name);
            project.WorkflowNameAr.ShouldBe(name);
            project.EndsAt.ShouldBe(ends);

            var listed = await context.PostWorkflows.WithSpecification(new PostWorkflowListSpec(kind)).ToListAsync(Ct);
            listed.Count.ShouldBe(2);
            PostWorkflow.DefaultFor(listed, kind, press)!.PressId.ShouldBe(press);
            (await context.PostWorkflows.WithSpecification(new PostWorkflowsOfKindSpec(kind)).ToListAsync(Ct)).Count.ShouldBe(2);
            (await context.PostWorkflows.WithSpecification(new PostWorkflowByIdSpec(listed[0].Id)).SingleAsync(Ct)).Name.ShouldBe(name);
        }

        // A second default of the same kind and scope.
        await using (var context = Context(connection))
        {
            var second = PostWorkflow.Create(kind, press, "another", 1, "Another", null, "desk", Now);
            second.MakeDefault("acme", "desk", Now);
            context.Add(second);
            await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(Ct));
        }
        // A second project of the post that project 42 already is the draft of; projects without a post share no key.
        await using (var context = Context(connection))
        {
            var project = await context.Projects.SingleAsync(p => p.Id == planned, Ct);
            project.AttachDraft(42, "pub", Now);
            await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(Ct));
        }
    }

    /// <summary>
    /// Takes the database back to before the workflow list, with the bindings and projects written so far, adds a second
    /// project of one post (nothing refused that then), and upgrades again.
    /// </summary>
    private async Task UpgradeToPostWorkflowsAsync(string connection, int proposalId, Guid[] units, string path)
    {
        Guid older, younger;
        await using (var context = Context(connection))
        {
            var proposal = await context.Proposals.WithSpecification(new ProposalByIdSpec(proposalId)).SingleAsync(Ct);
            var first = PostProject.Approve(proposal, "post.news", units[^1], path, ["politics"], "desk", null, Now.AddHours(-2));
            var second = PostProject.Approve(proposal, "post.news", units[^1], path, ["politics"], "desk", null, Now.AddHours(-1));
            first.AttachDraft(77, "pub-77", Now);
            second.AttachDraft(77, "pub-77", Now);
            context.AddRange(first, second);
            context.Entry(first).Property(p => p.PostKey).CurrentValue = null;
            context.Entry(second).Property(p => p.PostKey).CurrentValue = null;

            context.AddRange(
                WorkflowBinding.Create(BindingKind.Post, "post.photo", units[1], path, "photo", 3, "chief", Now),
                // The same workflow in another unit is one entry; without a version it is another.
                WorkflowBinding.Create(BindingKind.Post, "post.photo", units[2], path, "photo", 3, "chief", Now),
                WorkflowBinding.Create(BindingKind.Post, "post.photo", units[3], path, "photo", null, "chief", Now),
                WorkflowBinding.Create(BindingKind.Content, "block.photo", units[1], path, "block", 1, "chief", Now));
            await context.SaveChangesAsync(Ct);
            (older, younger) = (first.Id, second.Id);
        }

        await using (var context = Context(connection))
        {
            var all = context.Database.GetMigrations().ToList();
            var at = all.FindIndex(m => m.EndsWith("_PostWorkflows", StringComparison.Ordinal));
            at.ShouldBeGreaterThan(0);
            await context.GetService<IMigrator>().MigrateAsync(all[at - 1], Ct);
            await context.Database.MigrateAsync(Ct);
        }

        await using (var context = Context(connection))
        {
            var projects = await context.Projects.AsNoTracking().ToListAsync(Ct);
            projects.Single(p => p.Id == older).PostKey.ShouldBe(PostProject.KeyOfPost("acme", 77));
            projects.Single(p => p.Id == younger).PostKey.ShouldBeNull();
            projects.ShouldContain(p => p.PostKey == PostProject.KeyOfPost("acme", 42));
            projects.ShouldAllBe(p => p.PressId == null);

            var converted = await context.PostWorkflows.AsNoTracking().ToListAsync(Ct);
            converted.ShouldAllBe(w => w.PressId == PostWorkflow.SystemPress && w.NeedsReview && !w.Choosable && !w.IsDefault
                                       && w.TenantId == "acme" && w.Name == w.DefinitionId && w.Version == 1);
            var bound = (await context.Bindings.AsNoTracking().Where(b => b.KindType == BindingKind.Post).ToListAsync(Ct))
                .Select(b => (b.Kind, b.DefinitionId, b.DefinitionVersion)).Distinct().ToList();
            converted.Select(w => (w.PostKind, w.DefinitionId, w.DefinitionVersion)).ShouldBe(bound, ignoreOrder: true);
            converted.Where(w => w.PostKind == "post.photo").Select(w => w.DefinitionVersion).ShouldBe([3, null], ignoreOrder: true);
            converted.ShouldNotContain(w => w.PostKind == "block.photo");
        }
    }

    private async Task ProjectsAsync(string connection, int proposalId, Guid[] units, string path, string[] categories, string note)
    {
        var kind = new string('k', PostProject.PostKindMaxLength);
        var publicId = new string('p', PostProject.PostPublicIdMaxLength);
        var error = new string('خ', PostProject.ErrorMaxLength);
        var section = units[^1];
        int before;
        Guid first, second;

        await using (var context = Context(connection))
        {
            var proposal = await context.Proposals.WithSpecification(new ProposalByIdSpec(proposalId)).SingleAsync(Ct);
            proposal.Submit("author", 1, Now);
            await context.SaveChangesAsync(Ct);
            before = await context.Set<OutboxMessage>().CountAsync(Ct);
        }
        await using (var context = Context(connection))
        {
            var proposal = await context.Proposals.WithSpecification(new ProposalByIdSpec(proposalId)).SingleAsync(Ct);
            proposal.Approve("desk", note, Now);
            var one = PostProject.Approve(proposal, kind, section, path, categories, "desk", note, Now);
            var two = PostProject.Approve(proposal, "post.news", section, path, ["politics"], "desk", null, Now.AddSeconds(1));
            context.AddRange(one, two);
            await context.SaveChangesAsync(Ct);
            (first, second) = (one.Id, two.Id);
        }
        await using (var context = Context(connection))
        {
            // The decision, and for each project its creation and its assignment.
            (await context.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(before + 5);
            (await context.Proposals.AsNoTracking().SingleAsync(Ct)).State.ShouldBe(ProposalState.Approved);

            var one = await context.Projects.WithSpecification(new ProjectByIdSpec(first)).SingleAsync(Ct);
            one.AttachDraft(42, publicId, Now);
            one.Report(ProjectState.NeedsModeration, 1, note, "elsa", Now);
            var two = await context.Projects.WithSpecification(new ProjectByIdSpec(second)).SingleAsync(Ct);
            two.BeginDraft("desk", Now, TimeSpan.FromSeconds(90), false);
            two.DraftUnknown(error, release: false, Now);
            await context.SaveChangesAsync(Ct);
        }

        await using (var stale = Context(connection))
        await using (var context = Context(connection))
        {
            var old = await stale.Projects.WithSpecification(new ProjectByIdSpec(first)).SingleAsync(Ct);
            var project = await context.Projects.WithSpecification(new ProjectByIdSpec(first)).SingleAsync(Ct);
            project.Fix(kind, section, path, categories, "desk", null, Now);
            await context.SaveChangesAsync(Ct);
            var published = await context.Set<OutboxMessage>().CountAsync(Ct);

            old.Kill("desk", "late", Now);
            await Should.ThrowAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync(Ct));
            (await context.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(published);
        }

        await using (var context = Context(connection))
        {
            var one = await context.Projects.AsNoTracking().SingleAsync(p => p.Id == first, Ct);
            one.PostKind.ShouldBe(kind);
            one.PostPublicId.ShouldBe(publicId);
            one.Categories.ShouldBe(categories);
            one.SectionPath.ShouldBe(path);
            one.ProposalUnitPath.ShouldBe(path);
            one.ApprovalNumber.ShouldBe(2);
            one.State.ShouldBe(ProjectState.Approved);
            one.CreatedAt.ShouldBe(Now);

            var two = await context.Projects.AsNoTracking().SingleAsync(p => p.Id == second, Ct);
            two.DraftError.ShouldBe(error);
            two.DraftBy.ShouldBe("desk");
            two.DraftStartedAt.ShouldBe(Now);
            two.DraftKeyed.ShouldBeTrue();
            two.PostId.ShouldBeNull();
            two.ApprovalNote.ShouldBeNull();

            async Task<Guid[]> List(ISpecification<PostProject> spec) =>
                [.. (await context.Projects.WithSpecification(spec).ToListAsync(Ct)).Select(p => p.Id)];

            (await List(new ProjectsOfProposalSpec(proposalId))).ShouldBe([first, second]);
            (await List(new ProjectsOfPostSpec(42))).ShouldBe([first]);
            (await List(new ProjectsOfPostsSpec([7, 42]))).ShouldBe([first]);
            (await List(new ProjectsInUnitTreeSpec($"/{units[0]:N}"))).Length.ShouldBe(2);
            (await List(new ProjectsInUnitTreeSpec($"/{Guid.NewGuid():N}"))).ShouldBeEmpty();

            // Newest first, and the count ignores the page.
            var page = new ProjectListSpec(new ProjectFilter(), null, 1, 1);
            (await List(page)).ShouldBe([second]);
            (await new EfRepository<PostProject>(context).CountAsync(page, Ct)).ShouldBe(2);
            var narrowed = new ProjectFilter(ProjectState.Approved, proposalId, 42, $"{units[2]:N}");
            (await List(new ProjectListSpec(narrowed, null, 1, 10))).ShouldBe([first]);

            var nobody = $"{Guid.NewGuid():N}";
            async Task<int> Visible(string[] moderated, string[] followed, string user) =>
                (await List(new ProjectListSpec(new ProjectFilter(), new ProjectVisibility(moderated, followed, user), 1, 10))).Length;
            (await Visible([], [], "author")).ShouldBe(2);
            (await Visible([], [], "stranger")).ShouldBe(0);
            (await Visible([nobody, $"{units[1]:N}"], [], "stranger")).ShouldBe(2);
            (await Visible([nobody], [nobody, $"{units[5]:N}"], "stranger")).ShouldBe(2);
            (await Visible([nobody], [nobody], "stranger")).ShouldBe(0);
        }
    }

    private async Task BindingsAndRulesAsync(string connection, Guid[] units, string path)
    {
        var kind = new string('k', WorkflowBinding.KindMaxLength);
        var definition = new string('d', WorkflowBinding.DefinitionIdMaxLength);
        await using (var context = Context(connection))
        {
            context.Add(WorkflowBinding.Create(BindingKind.Post, kind, units[^1], path, definition, 7, "chief", Now));
            context.Add(WorkflowBinding.Create(BindingKind.Content, kind, units[^1], path, "d", null, "chief", Now));
            context.Add(RoutingRule.Create(new string('c', RoutingRule.KindMaxLength), null,
                new string('t', RoutingRule.TagMaxLength), 1, "chief", Now));
            context.Add(RoutingRule.Create(RoutingRule.AnyKind, units[2], null, 0, "chief", Now));
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = Context(connection))
        {
            var bindings = new EfRepository<WorkflowBinding>(context);
            var post = (await bindings.ListAsync(new BindingsOfKindSpec(BindingKind.Post, kind), Ct)).ShouldHaveSingleItem();
            post.DefinitionId.ShouldBe(definition);
            post.DefinitionVersion.ShouldBe(7);
            (await bindings.ListAsync(new BindingsOfTypeSpec(BindingKind.Content), Ct)).ShouldHaveSingleItem()
                .DefinitionVersion.ShouldBeNull();
            (await bindings.ListAsync(new BindingListSpec(null, null, $"{units[3]:N}"), Ct)).Count.ShouldBe(2);
            (await bindings.ListAsync(new BindingListSpec(BindingKind.Post, kind, $"{Guid.NewGuid():N}"), Ct)).ShouldBeEmpty();
            (await new EfRepository<RoutingRule>(context).ListAsync(new RoutingRulesSpec(), Ct))
                .Select(r => r.ContentKind[..1]).ShouldBe(["*", "c"]);

            // What the setup errors, the announcements and the live boards ask.
            var projects = new EfRepository<PostProject>(context);
            (await projects.ListAsync(new ProjectsAwaitingWorkflowSpec(), Ct)).ShouldHaveSingleItem();
            (await projects.ListAsync(new ProjectsAwaitingWorkflowSpec("post.news", $"{units[0]:N}"), Ct)).ShouldBeEmpty();
            (await projects.FirstOrDefaultAsync(new AnyProjectUnderSpec($"{units[4]:N}"), Ct)).ShouldNotBeNull();
            (await new EfRepository<Proposal>(context).FirstOrDefaultAsync(new AnyProposalUnderSpec($"{units[4]:N}"), Ct))
                .ShouldNotBeNull();
        }

        // One binding per kind and unit, whatever the application checked.
        await using (var context = Context(connection))
        {
            context.Add(WorkflowBinding.Create(BindingKind.Post, kind, units[^1], path, "other", null, "chief", Now));
            await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(Ct));
        }
    }

    private async Task WorkloadAsync(string connection, Guid[] units, string path)
    {
        var user = new string('u', ShiftAttendance.UserIdMaxLength);
        var roles = new[] { new string('r', 300), new string('s', 300) };
        var item = new string('i', WorkItemRecord.ItemIdMaxLength);
        var longName = new string('m', WorkItemRecord.ModuleMaxLength);
        var snapshot = new ShiftSnapshot(1, units[^1], path, 5, Now, Now.AddHours(8), true, null, null,
            [.. roles.Select(r => new ShiftMemberSnapshot(user, r, false, Now, null, null, "present"))]);

        await using (var context = Context(connection))
        {
            var projector = new WorkloadProjector(new WorkloadStore(context));
            // Twice in one unit of work, before anything is saved: one record each.
            for (var i = 0; i < 2; i++)
            {
                await projector.ShiftAsync(snapshot, false, Now, Ct);
                await projector.CheckedOutAsync(new ShiftCheckedOut(2, units[^1], "amal", Now, "amal", false, "present"), Ct);
                await projector.ItemAsync(new WorkItemSnapshot(new WorkItemRef(longName, "task", item), "t",
                    new string('s', WorkItemRecord.StateMaxLength), WorkItemAssignee.User(user), null, null), Now, Ct);
                await projector.ItemAsync(new WorkItemSnapshot(new WorkItemRef("content", "content", "a"), "t", "accepted",
                    WorkItemAssignee.User(user), null, null), Now, Ct);
                // No state and no assignee: Oracle stores the missing values as nulls.
                await projector.RemovedAsync("content", "content", "b", Now, Ct);
            }
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = Context(connection))
        {
            var store = new WorkloadStore(context);
            var closed = ClosedWorkItemStates.Of(new NewsRoomOptions().ClosedStateKeys());
            var counts = await store.OpenItemCountsAsync([user, "nobody"], closed, Ct);
            counts.ShouldHaveSingleItem().ShouldBe(new KeyValuePair<string, int>(user, 1));
            (await store.OpenItemCountsAsync([user], ClosedWorkItemStates.None, Ct))[user].ShouldBe(2);
            // A module's declared closed states, per module and type, translate on every database too.
            var declared = new ClosedWorkItemStates([],
            [
                new DeclaredClosedStates("content", "content", ["accepted"]),
                new DeclaredClosedStates(longName, "task", [new string('s', WorkItemRecord.StateMaxLength)])
            ]);
            (await store.OpenItemCountsAsync([user], declared, Ct)).ShouldBeEmpty();
            // A type that is never work, whatever its state, translates too.
            (await store.OpenItemCountsAsync([user], ClosedWorkItemStates.Of([], ["content:content", longName + ":task"]), Ct))
                .ShouldBeEmpty();

            var shift = (await store.RunningShiftsAsync(units[^1], Now, Ct)).ShouldHaveSingleItem();
            shift.UnitPath.ShouldBe(path);
            shift.SnapshotAt.ShouldBe(Now);
            (await store.RunningShiftsAsync(units[^1], Now.AddHours(9), Ct)).ShouldBeEmpty();
            var here = (await store.AttendanceOfShiftsAsync([1, 2], Ct)).ToDictionary(a => a.ShiftId);
            here[1].Present.ShouldBeTrue();
            here[1].RoleKeys.ShouldBe([roles[0]]); // the second does not fit
            here[2].Present.ShouldBeFalse();
            (await store.AttendanceOfShiftsAsync([], Ct)).ShouldBeEmpty();

            (await store.OpenShiftsOfSectionAsync(5, Ct)).ShouldHaveSingleItem();
            (await store.OpenShiftsInTreeAsync($"/{units[0]:N}", Ct)).ShouldHaveSingleItem();
            (await store.OpenShiftsBetweenAsync(Now.AddDays(-1), Now.AddDays(1), Ct)).ShouldHaveSingleItem();
            (await store.KnownUsersAsync("content", Ct)).ShouldBe([user]);
            (await store.ItemsOfUserAsync("content", "content", user, Ct)).ShouldHaveSingleItem().ItemId.ShouldBe("a");
            (await context.WorkItems.AsNoTracking().SingleAsync(i => i.ItemId == "b", Ct)).Removed.ShouldBeTrue();
        }

        // A record never applied to keeps the oldest time, which every engine stores.
        await using (var context = Context(connection))
        {
            var store = new WorkloadStore(context);
            await store.ShiftAsync(3, Ct);
            await store.SaveAsync(Ct);
        }
        await using (var context = Context(connection))
        {
            (await context.Shifts.AsNoTracking().SingleAsync(s => s.ShiftId == 3, Ct)).SnapshotAt.ShouldBe(DateTimeOffset.UnixEpoch);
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
