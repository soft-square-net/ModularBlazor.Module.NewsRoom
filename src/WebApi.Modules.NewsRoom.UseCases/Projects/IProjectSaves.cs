using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>A save that may lose a race and be repeated (implemented in Infrastructure).</summary>
public interface IProjectSaves
{
    /// <summary>
    /// Saves the tracked changes. False when someone else changed the project, or took its draft post, first: every
    /// unsaved change, the events it raised included, is dropped, so the caller reads it again.
    /// </summary>
    Task<bool> TrySaveAsync(PostProject project, CancellationToken ct);
}
