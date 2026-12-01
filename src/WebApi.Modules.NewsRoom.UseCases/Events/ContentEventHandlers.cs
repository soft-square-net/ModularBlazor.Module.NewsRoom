using Microsoft.Extensions.Logging;
using soft.square.net.Content.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;

/// <summary>
/// <c>content.post-state-changed.v1</c>: a project follows its post into Scheduled and Published, wherever in Content that
/// was done. Runs in the platform's inbox transaction, so it never saves.
/// </summary>
public sealed class PostStateChangedHandler(IReadRepository<PostProject> projects, TimeProvider clock, ILogger<PostStateChangedHandler> log)
    : IIntegrationEventHandler
{
    public const string Pattern = ContentEventTypes.PostStateChanged;

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var changed = envelope.DataAs<ContentFeedEvent>();
        if (changed.PostId is not { } postId) return;

        // The specification tracks what it returns, so the platform saves the change with the inbox row.
        foreach (var project in await projects.ListAsync(new ProjectsOfPostSpec(postId), ct))
        {
            if (project.State == ProjectState.Killed && changed.PostState is "Published" or "Scheduled")
                log.LogWarning("Project {Project} is killed, but its post {Post} is {PostState} in Content: unpublish it there",
                    project.Id, postId, changed.PostState);
            if (project.ReflectPostState(changed.PostState, changed.Version, changed.By, clock.GetUtcNow()))
                log.LogInformation("Project {Project} follows post {Post}: {State}", project.Id, postId, project.State);
        }
    }
}

/// <summary>
/// <c>content.post-unpublished.v1</c>: a published project whose post was taken down goes back to the desk. Runs in the
/// platform's inbox transaction, so it never saves.
/// </summary>
public sealed class PostUnpublishedHandler(IReadRepository<PostProject> projects, TimeProvider clock, ILogger<PostUnpublishedHandler> log)
    : IIntegrationEventHandler
{
    public const string Pattern = ContentEventTypes.PostUnpublished;

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var gone = envelope.DataAs<PostUnpublished>();
        // The specification tracks what it returns, so the platform saves the change with the inbox row.
        foreach (var project in await projects.ListAsync(new ProjectsOfPostSpec(gone.PostId), ct))
            if (project.ReflectUnpublished(gone.Version, gone.By, clock.GetUtcNow()))
                log.LogInformation("Project {Project}: post {Post} was taken down in Content: {State}", project.Id, gone.PostId,
                    project.State);
    }
}

/// <summary>
/// <c>content.post-categories-changed.v1</c>: a project keeps its post's categories. Whether its Section still serves them
/// is checked by the workflow, which reports NeedsModeration when it does not.
/// </summary>
public sealed class PostCategoriesChangedHandler(IReadRepository<PostProject> projects, TimeProvider clock) : IIntegrationEventHandler
{
    public const string Pattern = ContentEventTypes.PostCategoriesChanged;

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var changed = envelope.DataAs<PostCategoriesChanged>();
        // The primary category goes first, as the event sends them.
        List<string> categories = [changed.PrimaryCategoryId, .. changed.Categories.Where(c => c != changed.PrimaryCategoryId)];
        foreach (var project in await projects.ListAsync(new ProjectsOfPostSpec(changed.PostId), ct))
            project.ReflectCategories(categories, changed.Version, clock.GetUtcNow());
    }
}
