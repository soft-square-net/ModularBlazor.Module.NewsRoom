using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// A moderator chooses the workflow of a project approved while none was listed for its kind and press. With the draft
/// there already, the workflow service is told that the project has one now.
/// </summary>
public sealed record ChooseProjectWorkflowCommand(Guid Id, int Version, int WorkflowId) : ICommand<Result<ProjectDto>>;

public sealed class ChooseProjectWorkflowHandler(IRepository<PostProject> projects, ProjectAccess access,
    PostWorkflowChoices workflows, IIntegrationEvents events, IProjectSaves saves, ProjectViews views, TimeProvider clock)
    : ICommandHandler<ChooseProjectWorkflowCommand, Result<ProjectDto>>
{
    public async ValueTask<Result<ProjectDto>> Handle(ChooseProjectWorkflowCommand command, CancellationToken ct)
    {
        var loaded = await access.ModeratedAsync(projects, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProjectDto)!);
        var project = loaded.Value;
        if (project.PressId is not { } press)
            return Result<ProjectDto>.Conflict(
                "This project was approved before workflows were chosen: its unit's binding says what runs.");

        var selected = await workflows.SelectAsync(project.PostKind, press, command.WorkflowId, "project", ct);
        if (!selected.IsSuccess) return selected.Map(_ => default(ProjectDto)!);
        try
        {
            project.ChooseWorkflow(selected.Value.Workflow!, clock.GetUtcNow());
        }
        catch (DomainException e)
        {
            return Result<ProjectDto>.Conflict(e.Message);
        }

        // Without a draft there is nothing to start yet: attaching the draft announces the project.
        if (project.PostId is not null)
            events.Publish(NewsRoomEventTypes.ProjectBindingAvailable, ProjectEventData.Approved(project.Snapshot()),
                NewsRoomEventTypes.ProjectSubject(project.Id), project.SectionPath);
        return await saves.TrySaveAsync(project, ct)
            ? await views.OfAsync(project, ct)
            : Result<ProjectDto>.Conflict(ProjectResults.Raced);
    }
}
