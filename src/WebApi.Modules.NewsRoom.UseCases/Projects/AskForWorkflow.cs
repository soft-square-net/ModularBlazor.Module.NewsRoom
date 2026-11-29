using Microsoft.Extensions.Logging;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Events;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// Asks the workflow service again to start an approved project's workflow, for when it gave up: the platform delivers an
/// event a few times and then keeps it as a dead letter, and <c>project-approved</c> is published once.
/// <para>It publishes <c>project-binding-available</c> again. The workflow service starts one workflow per project and
/// leaves a project that has one alone, so asking twice, or asking about a project whose workflow runs, starts nothing
/// twice.</para>
/// </summary>
public sealed record AskForWorkflowCommand(Guid Id) : ICommand<Result<ProjectDto>>;

public sealed class AskForWorkflowHandler(IRepository<PostProject> projects, IReadRepository<WorkflowBinding> bindings,
    ProjectAccess access, ProposalAccess grants, PostWorkflowAccess presses, IIntegrationEvents events, IProjectSaves saves,
    ProjectViews views,
    ILogger<AskForWorkflowHandler> log) : ICommandHandler<AskForWorkflowCommand, Result<ProjectDto>>
{
    public async ValueTask<Result<ProjectDto>> Handle(AskForWorkflowCommand command, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<ProjectDto>.Unauthorized("Sign in first.");
        var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(command.Id), ct);
        if (project is null || !await access.CanSeeAsync(project, ct))
            return Result<ProjectDto>.NotFound(ProjectResults.NotFoundMessage(command.Id));

        if (project.PressId is { } press)
        {
            if (project.WorkflowDefinitionId is null) return Result<ProjectDto>.Conflict(ProjectViews.NoWorkflowChosen);
            // Whoever manages the list the chosen workflow came from.
            var scope = project.WorkflowIsSystem ? PostWorkflow.SystemPress : press;
            if (!(await presses.ManagedAsync(ct)).CanChange(scope))
                return Result<ProjectDto>.Forbidden(PostWorkflowRules.Needs(scope));
        }
        else
        {
            // Whoever manages the binding that applies could ask for this already, by removing it and adding it again.
            var candidates = await bindings.ListAsync(new BindingsOfKindSpec(BindingKind.Post, project.PostKind), ct);
            if (WorkflowBinding.Nearest(candidates, project.SectionPath) is not { } binding)
                return Result<ProjectDto>.Conflict(ProjectViews.MissingBinding(project));
            if (!await grants.HasAsync(NewsRoomPermissions.Manage, binding.UnitPath, ct))
                return Result<ProjectDto>.Forbidden(
                    $"This needs {NewsRoomPermissions.Manage} on unit {binding.UnitId:N}, whose workflow binding applies, or on one of its parent units.");
        }

        // In any later state a workflow, or Contents, has already reported on it.
        if (project.State != ProjectState.Approved || project.PostId is null)
            return Result<ProjectDto>.Conflict("Only an approved project with a draft post can still wait for its workflow to start.");

        events.Publish(NewsRoomEventTypes.ProjectBindingAvailable, ProjectEventData.Approved(project.Snapshot()),
            NewsRoomEventTypes.ProjectSubject(project.Id), project.SectionPath);
        log.LogInformation("{User} asked for the workflow of project {ProjectId} again.", me, project.Id);
        // Saves the event's outbox row; the project itself does not change.
        return await saves.TrySaveAsync(project, ct)
            ? await views.OfAsync(project, ct)
            : Result<ProjectDto>.Conflict(ProjectResults.Raced);
    }
}
