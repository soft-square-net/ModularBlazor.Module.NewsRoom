using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

/// <summary>
/// <c>newsroom.project-binding-available.v1</c> for the approved projects that waited for a workflow. A project's
/// <c>project-approved</c> is published once, so without this one a project approved before its binding existed would
/// never get a workflow once the workflow service gave up on it.
/// </summary>
public sealed class BindingAnnouncer(IIntegrationEvents events)
{
    /// <summary>
    /// Adds the event to the outbox (sent by the caller's save) for every project that had no binding before and has one
    /// after. Returns how many.
    /// </summary>
    public int Announce(IEnumerable<(PostProject Project, string PathBefore, string PathAfter)> waiting,
        IReadOnlyList<WorkflowBinding> before, IReadOnlyList<WorkflowBinding> after)
    {
        var count = 0;
        foreach (var (project, pathBefore, pathAfter) in waiting)
        {
            if (Resolves(before, project.PostKind, pathBefore) || !Resolves(after, project.PostKind, pathAfter)) continue;
            var data = ProjectEventData.Approved(project.Snapshot() with { SectionPath = pathAfter });
            events.Publish(NewsRoomEventTypes.ProjectBindingAvailable, data, NewsRoomEventTypes.ProjectSubject(project.Id), pathAfter);
            count++;
        }
        return count;
    }

    private static bool Resolves(IEnumerable<WorkflowBinding> bindings, string postKind, string sectionPath) =>
        WorkflowBinding.Nearest(bindings.Where(b => b.KindType == BindingKind.Post && b.Kind == postKind), sectionPath) is not null;
}
