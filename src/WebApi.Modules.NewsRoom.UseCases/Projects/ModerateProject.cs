using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// A moderator corrects a project: in NeedsModeration (which approves it again, so the workflow checks it again) or while
/// it has no draft post. What is not given stays. New categories are first set on the post in Content, as the moderator.
/// </summary>
public sealed record FixProjectCommand(Guid Id, int Version, string? PostKind, Guid? SectionId, IReadOnlyList<string>? Categories,
    string? Note) : ICommand<Result<ProjectDto>>;

/// <summary>A moderator stops a project before it is published. The post in Content stays as it is.</summary>
public sealed record KillProjectCommand(Guid Id, int Version, string? Reason) : ICommand<Result<ProjectDto>>;

/// <summary>
/// A moderator asks again for the draft post of a project that has none. Repeating it never makes a second post
/// (<see cref="DraftPosts"/>); with the draft already there it just returns the project.
/// </summary>
/// <param name="AbandonEarlier">States that another user's request of unknown outcome made no post.</param>
public sealed record DraftProjectPostCommand(Guid Id, int Version, bool AbandonEarlier) : ICommand<Result<ProjectDto>>;

public sealed class FixProjectHandler(IRepository<PostProject> projects, ProjectAccess access, ProjectChoices choices,
    IContentPosts content, IProjectSaves saves, ProjectViews views, TimeProvider clock, ILogger<FixProjectHandler> log)
    : ICommandHandler<FixProjectCommand, Result<ProjectDto>>
{
    public async ValueTask<Result<ProjectDto>> Handle(FixProjectCommand command, CancellationToken ct)
    {
        var loaded = await access.ModeratedAsync(projects, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProjectDto)!);
        var project = loaded.Value;
        try { project.CheckCanFix(command.PostKind?.Trim()); }
        catch (DomainException e) { return Result<ProjectDto>.Conflict(e.Message); }

        var choice = await choices.CheckAsync(command.PostKind ?? project.PostKind, command.SectionId ?? project.SectionId,
            command.Categories is { Count: > 0 } wanted ? wanted : project.Categories, "project", ct);
        if (!choice.IsSuccess) return choice.Map(_ => default(ProjectDto)!);

        if (project.PostId is { } postId && command.Categories is { Count: > 0 })
        {
            var set = await SetCategoriesAsync(postId, choice.Value.Categories, ct);
            if (!set.IsSuccess) return set.As<ProjectDto>();
        }

        // Content's own event about the categories may arrive in between, so the save is tried again on the newer project.
        var state = project.State;
        var approval = project.ApprovalNumber;
        for (var attempt = 0; ; attempt++)
        {
            project.Fix(choice.Value.PostKind, choice.Value.SectionId, choice.Value.SectionPath, choice.Value.Categories,
                access.UserId!, command.Note, clock.GetUtcNow());
            if (await saves.TrySaveAsync(project, ct)) return await views.OfAsync(project, ct);
            project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(command.Id), ct);
            if (attempt >= 2 || project is null || project.State != state || project.ApprovalNumber != approval)
                return Result<ProjectDto>.Conflict(ProjectResults.Raced);
        }
    }

    /// <summary>The post's categories become the moderator's choice; nothing is sent when they already are.</summary>
    private async Task<Result> SetCategoriesAsync(int postId, IReadOnlyList<string> categories, CancellationToken ct)
    {
        try
        {
            var post = await content.FindAsync(postId, ct);
            if (post is null)
                return Result.Conflict($"Post {postId} cannot be read in Content: it is gone, or you may not see it.");
            if (post.Categories.Count > 0 && post.Categories[0] == categories[0]
                && post.Categories.ToHashSet(StringComparer.Ordinal).SetEquals(categories))
                return Result.Success();
            await content.SetCategoriesAsync(postId, post.Version, categories, ct);
            return Result.Success();
        }
        catch (ContentRefusedException e)
        {
            var message = $"Content refused the new categories ({e.Status}): {e.Message}";
            return e.Status == 403 ? Result.Forbidden(message) : Result.Conflict(message);
        }
        catch (ContentUnavailableException e)
        {
            log.LogWarning(e, "The categories of post {Post} were not confirmed: {Reason}", postId, e.Message);
            return Result.Unavailable($"Content did not confirm the new categories ({e.Message}); try again later.");
        }
    }
}

public sealed class KillProjectHandler(IRepository<PostProject> projects, ProjectAccess access, ProjectViews views, TimeProvider clock)
    : ICommandHandler<KillProjectCommand, Result<ProjectDto>>
{
    public async ValueTask<Result<ProjectDto>> Handle(KillProjectCommand command, CancellationToken ct)
    {
        var loaded = await access.ModeratedAsync(projects, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProjectDto)!);
        if (string.IsNullOrWhiteSpace(command.Reason))
            return Result<ProjectDto>.Invalid(new ValidationError("reason", "Say why the project is killed."));

        loaded.Value.Kill(access.UserId!, command.Reason, clock.GetUtcNow());
        await projects.UpdateAsync(loaded.Value, ct);
        return await views.OfAsync(loaded.Value, ct);
    }
}

public sealed class DraftProjectPostHandler(IRepository<PostProject> projects, ProjectAccess access, DraftPosts drafts,
    ProjectViews views)
    : ICommandHandler<DraftProjectPostCommand, Result<ProjectDto>>
{
    public async ValueTask<Result<ProjectDto>> Handle(DraftProjectPostCommand command, CancellationToken ct)
    {
        var loaded = await access.ModeratedAsync(projects, command.Id, command.Version, ct);
        // With the draft already there, a repeated request answers with it, whatever version it read.
        if (loaded.Status == ResultStatus.Conflict
            && await projects.FirstOrDefaultAsync(new ProjectByIdSpec(command.Id), ct) is { PostId: not null } done)
            return await views.OfAsync(done, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProjectDto)!);

        var made = await drafts.CreateAsync(loaded.Value, access.UserId!, command.AbandonEarlier, ct);
        return made.IsSuccess ? await views.OfAsync(made.Value, ct) : made.Map(ProjectDto.From);
    }
}
