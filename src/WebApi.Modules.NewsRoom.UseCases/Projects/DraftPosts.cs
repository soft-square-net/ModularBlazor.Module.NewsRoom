using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// Makes a project's draft post in Content, once. Content's create call takes no idempotency key, so:
/// <list type="number">
/// <item>the request is claimed on the project and saved before Content is called, so two requests never run together;</item>
/// <item>when an earlier request's outcome is unknown (a timeout, a lost answer, a crash), the caller's drafts are searched
/// first for a post of the same kind, title and categories made since then, that no project has: it is taken over;</item>
/// <item>the claim is dropped only when Content certainly made nothing.</item>
/// </list>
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
        bool lookFirst;
        try
        {
            lookFirst = project.BeginDraft(by, clock.GetUtcNow(), TimeSpan.FromSeconds(options.Value.DraftLeaseSeconds), abandonEarlier);
        }
        catch (DomainException e)
        {
            return Result<PostProject>.Conflict(e.Message);
        }
        if (!await saves.TrySaveAsync(project, ct)) return Result<PostProject>.Conflict(Raced);

        var sent = false;
        try
        {
            if (lookFirst && await FindEarlierAsync(project, by, since!.Value, ct) is { } earlier)
            {
                log.LogInformation("Project {Project}: post {Post} of an earlier request is taken over", project.Id, earlier.Id);
                return await AttachAsync(project.Id, earlier);
            }
            // From here on, an earlier request is known to have made nothing.
            lookFirst = false;

            var kind = (await kinds.ListAsync(ct)).FirstOrDefault(k => k.Key == project.PostKind);
            if (kind is null)
                return await NotMadeAsync(project.Id, $"'{project.PostKind}' is not a published DynamicFields root post field.", false, ct);
            var values = await kinds.ValuesAsync(kind.Key, kind.Version, ct);
            var proposal = await proposals.FirstOrDefaultAsync(new ProposalByIdSpec(project.ProposalId), ct)
                           ?? throw new InvalidOperationException($"Project {project.Id} has no proposal {project.ProposalId}.");

            var draft = DraftSeed.Of(project, kind, values, proposal.ValuesJson);
            sent = true;
            var made = await content.CreateAsync(draft, ct);
            return await AttachAsync(project.Id, made);
        }
        catch (ContentRefusedException e) when (!lookFirst)
        {
            return await NotMadeAsync(project.Id, $"Content refused the draft post ({e.Status}): {e.Message}", false, ct);
        }
        catch (Exception e) when (e is ContentRefusedException or ContentUnavailableException or PostKindsUnavailableException)
        {
            log.LogWarning(e, "Project {Project}: the draft post was not confirmed: {Reason}", project.Id, e.Message);
            var message = sent
                ? $"Content did not confirm the draft post ({e.Message}); retry later: the post is looked for before another is made."
                : $"The draft post could not be asked for ({e.Message}); try again later.";
            // Nothing was sent now: with no earlier unknown outcome there is nothing to remember.
            if (!sent && !lookFirst) return await NotMadeAsync(project.Id, message, true, ct);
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

    /// <summary>Not cancelled with the request: the post exists, so the project has to say so.</summary>
    private async Task<Result<PostProject>> AttachAsync(Guid projectId, ContentPost post)
    {
        var project = await ChangeAsync(projectId, p =>
        {
            if (p.PostId is null) p.AttachDraft(post.Id, post.PublicId, clock.GetUtcNow());
        }, CancellationToken.None);
        return project.PostId == post.Id
            ? project
            : Result<PostProject>.Conflict($"The project has post {project.PostId}; post {post.Id} was also made and should be removed in Content.");
    }

    private async Task<Result<PostProject>> NotMadeAsync(Guid projectId, string message, bool unavailable, CancellationToken ct)
    {
        await ChangeAsync(projectId, p => p.DraftNotMade(message, clock.GetUtcNow()), ct);
        return unavailable ? Result<PostProject>.Unavailable(message) : Result<PostProject>.Conflict(message);
    }

    /// <summary>Applies a change to the project as it is now, again when another save got in first.</summary>
    private async Task<PostProject> ChangeAsync(Guid projectId, Action<PostProject> change, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(projectId), ct)
                          ?? throw new InvalidOperationException($"Project {projectId} is gone.");
            change(project);
            if (await saves.TrySaveAsync(project, ct)) return project;
        }
        throw new InvalidOperationException($"Project {projectId} kept changing; it was not saved.");
    }
}
