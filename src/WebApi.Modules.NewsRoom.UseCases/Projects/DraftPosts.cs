using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// Makes a project's draft post in Content, once:
/// <list type="number">
/// <item>the request is claimed on the project and saved before Content is called;</item>
/// <item>it carries an idempotency key (<see cref="PostProject.DraftKey"/>), so when an earlier request's outcome is
/// unknown (a timeout, a lost answer, a crash), asking again gets the post made first, if there is one;</item>
/// <item>the claim is dropped only when Content certainly made nothing.</item>
/// </list>
/// A claim of unknown outcome made before requests had a key (<see cref="PostProject.DraftKeyed"/> false) is first looked
/// for among the caller's drafts: a post of the same kind, title and categories made since then, that no project has, is
/// taken over.
/// </summary>
public sealed class DraftPosts(IRepository<PostProject> projects, IReadRepository<Proposal> proposals, IProjectSaves saves,
    IContentPosts content, IPostKinds kinds, IOptions<NewsRoomOptions> options, TimeProvider clock, ILogger<DraftPosts> log)
{
    /// <summary>How far Content's clock may differ from this one when looking for an earlier request's post.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    private const string Raced = "The project changed while its draft post was asked for; reload it and try again.";

    /// <summary>
    /// Success with the project when it has its draft; otherwise why not (409 refused or busy, 503 outcome unknown or a
    /// service down), the reason also kept on the project.
    /// </summary>
    /// <param name="by">The caller, who owns the post Content makes.</param>
    public async Task<Result<PostProject>> CreateAsync(PostProject project, string by, bool abandonEarlier, CancellationToken ct)
    {
        if (project.PostId is not null) return project;
        var since = project.DraftStartedAt;
        bool earlier;
        try
        {
            earlier = project.BeginDraft(by, clock.GetUtcNow(), TimeSpan.FromSeconds(options.Value.DraftLeaseSeconds), abandonEarlier);
        }
        catch (DomainException e)
        {
            return Result<PostProject>.Conflict(e.Message);
        }
        if (!await saves.TrySaveAsync(project, ct)) return Result<PostProject>.Conflict(Raced);

        var key = project.DraftKey();
        // Whether an earlier request may have made a post that this one has not heard of.
        var unresolved = earlier;
        // Content knows no key of a claim made before requests had one.
        var lookFirst = earlier && !project.DraftKeyed;
        var sent = false;
        try
        {
            if (lookFirst)
            {
                if (await FindEarlierAsync(project, by, since!.Value, ct) is { } found)
                {
                    log.LogInformation("Project {Project}: post {Post} of an earlier request is taken over", project.Id, found.Id);
                    return await AttachAsync(project.Id, found);
                }
                // The earlier request is known to have made nothing.
                unresolved = false;
            }

            var kind = (await kinds.ListAsync(ct)).FirstOrDefault(k => k.Key == project.PostKind);
            if (kind is null)
            {
                var gone = $"'{project.PostKind}' is not a published DynamicFields root post field.";
                if (unresolved) throw new PostKindsUnavailableException(gone);
                return await NotMadeAsync(project.Id, gone, false, ct);
            }
            var values = await kinds.ValuesAsync(kind.Key, kind.Version, ct);
            var proposal = await proposals.FirstOrDefaultAsync(new ProposalByIdSpec(project.ProposalId), ct)
                           ?? throw new InvalidOperationException($"Project {project.Id} has no proposal {project.ProposalId}.");

            var draft = DraftSeed.Of(project, kind, values, proposal.ValuesJson);
            sent = true;
            var made = await content.CreateAsync(draft, key, ct);
            return await AttachAsync(project.Id, made);
        }
        // Content looks the key up before it checks what is asked, so these answers to the create call also say that no
        // post has the key. Another refusal (not signed in, forbidden, not found) may come from in front of Content, and
        // says nothing about an earlier request.
        catch (ContentRefusedException e) when (!unresolved || (sent && e.Status is 400 or 409 or 422))
        {
            return await NotMadeAsync(project.Id, $"Content refused the draft post ({e.Status}): {e.Message}", false, ct);
        }
        catch (Exception e) when (e is ContentRefusedException or ContentUnavailableException or PostKindsUnavailableException)
        {
            log.LogWarning(e, "Project {Project}: the draft post was not confirmed: {Reason}", project.Id, e.Message);
            var message = sent
                ? $"Content did not confirm the draft post ({e.Message}); retry later: if the post was made, the retry gets that one."
                : $"The draft post could not be asked for ({e.Message}); try again later.";
            // Nothing was sent now: with no earlier unknown outcome there is nothing to remember.
            if (!sent && !unresolved) return await NotMadeAsync(project.Id, message, true, ct);
            await ChangeAsync(project.Id, p => p.DraftUnknown(message, release: !sent, clock.GetUtcNow()), CancellationToken.None);
            return Result<PostProject>.Unavailable(message);
        }
    }

    private async Task<ContentPost?> FindEarlierAsync(PostProject project, string by, DateTimeOffset since, CancellationToken ct)
    {
        var ids = await content.MyDraftsAsync(project.PostKind, project.Categories[0], project.Title, ct);
        if (ids.Count == 0) return null;
        var taken = (await projects.ListAsync(new ProjectsOfPostsSpec(ids), ct)).Select(p => p.PostId).ToHashSet();
        var found = new List<ContentPost>();
        foreach (var id in ids.Where(i => !taken.Contains(i)))
        {
            if (await content.FindAsync(id, ct) is { } post && post.CreatedAt >= since - ClockSkew
                && post.OwnerId == by && post.PostKind == project.PostKind && post.Title == project.Title
                && post.Categories.Count > 0 && post.Categories[0] == project.Categories[0]
                && post.Categories.ToHashSet(StringComparer.Ordinal).SetEquals(project.Categories))
                found.Add(post);
        }
        return found.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).FirstOrDefault();
    }

    /// <summary>
    /// Not cancelled with the request: the post exists, so the project has to say so. A post is the draft of one project
    /// only, since its workflow run is bound to it once: an answer naming another project's post is not taken.
    /// </summary>
    private async Task<Result<PostProject>> AttachAsync(Guid projectId, ContentPost post)
    {
        string? taken = null;
        var project = await ChangeAsync(projectId, async p =>
        {
            taken = null;
            if (p.PostId is not null) return;
            var others = await projects.ListAsync(new ProjectsOfPostsSpec([post.Id]), CancellationToken.None);
            if (others.FirstOrDefault(o => o.Id != p.Id) is { } other)
            {
                taken = $"Content answered with post {post.Id}, which already is the draft of project {other.Id}.";
                p.DraftNotMade(taken, clock.GetUtcNow());
            }
            else
            {
                p.AttachDraft(post.Id, post.PublicId, clock.GetUtcNow());
            }
        }, CancellationToken.None);
        if (taken is not null) return Result<PostProject>.Conflict(taken);
        return project.PostId == post.Id
            ? project
            : Result<PostProject>.Conflict($"The project has post {project.PostId}; post {post.Id} was also made and should be removed in Content.");
    }

    private async Task<Result<PostProject>> NotMadeAsync(Guid projectId, string message, bool unavailable, CancellationToken ct)
    {
        await ChangeAsync(projectId, p => p.DraftNotMade(message, clock.GetUtcNow()), ct);
        return unavailable ? Result<PostProject>.Unavailable(message) : Result<PostProject>.Conflict(message);
    }

    private Task<PostProject> ChangeAsync(Guid projectId, Action<PostProject> change, CancellationToken ct) =>
        ChangeAsync(projectId, p =>
        {
            change(p);
            return Task.CompletedTask;
        }, ct);

    /// <summary>Applies a change to the project as it is now, again when another save got in first.</summary>
    private async Task<PostProject> ChangeAsync(Guid projectId, Func<PostProject, Task> change, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(projectId), ct)
                          ?? throw new InvalidOperationException($"Project {projectId} is gone.");
            await change(project);
            if (await saves.TrySaveAsync(project, ct)) return project;
        }
        throw new InvalidOperationException($"Project {projectId} kept changing; it was not saved.");
    }
}
