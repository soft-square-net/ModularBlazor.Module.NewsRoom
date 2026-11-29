using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>
/// A project as the API answers it, with its setup error: it waits for a workflow and none was chosen for it. A project
/// from before workflows were chosen has one while it is not final and nothing is bound to its post kind on its Section or
/// above. Worked out on every read, so it is gone as soon as there is a workflow.
/// </summary>
public sealed class ProjectViews(IReadRepository<WorkflowBinding> bindings)
{
    public const string NoWorkflowChosen =
        "No workflow was chosen for this post. A moderator has to choose one, once one is listed for its kind and press.";

    public static string MissingBinding(PostProject project) =>
        $"No workflow is bound to the post kind '{project.PostKind}' on Section {project.SectionId:N} or on a unit above it. " +
        $"Someone with {NewsRoomPermissions.Manage} has to add a binding.";

    public async Task<ProjectDto> OfAsync(PostProject project, CancellationToken ct) => (await OfAsync([project], ct))[0];

    public async Task<IReadOnlyList<ProjectDto>> OfAsync(IReadOnlyList<PostProject> projects, CancellationToken ct)
    {
        var all = projects.Any(p => !p.IsFinal && p.PressId is null)
            ? await bindings.ListAsync(new BindingsOfTypeSpec(BindingKind.Post), ct)
            : [];
        var byKind = all.ToLookup(b => b.Kind, StringComparer.Ordinal);
        return
        [
            .. projects.Select(p =>
            {
                var dto = ProjectDto.From(p);
                if (p.IsFinal) return dto;
                if (p.PressId is not null) return dto.NeedsWorkflow ? dto with { SetupError = NoWorkflowChosen } : dto;
                return WorkflowBinding.Nearest(byKind[p.PostKind], p.SectionPath) is not null
                    ? dto
                    : dto with { SetupError = MissingBinding(p) };
            })
        ];
    }
}
