using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

/// <summary>The workflow that applies to a kind in a unit.</summary>
public sealed record ResolveBindingQuery(string? KindType, string? Kind, Guid UnitId) : IQuery<Result<BindingResolution>>;

/// <summary>
/// A project's main workflow: the one chosen for it, or, for a project from before workflows were chosen, the binding of
/// its post kind on its Section or above.
/// </summary>
public sealed record GetProjectWorkflowQuery(Guid Id) : IQuery<Result<BindingResolution>>;

public sealed class ResolveBindingHandler(IReadRepository<WorkflowBinding> bindings, IUnitLookup units, ILogger<ResolveBindingHandler> log)
    : IQueryHandler<ResolveBindingQuery, Result<BindingResolution>>
{
    public async ValueTask<Result<BindingResolution>> Handle(ResolveBindingQuery query, CancellationToken ct)
    {
        if (BindingKinds.Parse(query.KindType) is not { } type) return Result<BindingResolution>.Invalid(BindingKinds.Invalid);
        var kind = query.Kind?.Trim();
        if (string.IsNullOrEmpty(kind) || kind.Length > WorkflowBinding.KindMaxLength)
            return Result<BindingResolution>.Invalid(new ValidationError("kind", "Name the kind."));

        var unit = await units.RequireUnitAsync(query.UnitId, "unitId", log, ct);
        if (!unit.IsSuccess) return unit.As<BindingResolution>();

        var candidates = await bindings.ListAsync(new BindingsOfKindSpec(type, kind), ct);
        return WorkflowBinding.Nearest(candidates, unit.Value.Path) is { } binding
            ? BindingResolution.Of(binding, unit.Value.Id)
            : Result<BindingResolution>.Conflict(
                $"No workflow is bound to the {BindingKinds.Name(type)} kind '{kind}' on unit {unit.Value.Id:N} or on a unit above it.");
    }
}

public sealed class GetProjectWorkflowHandler(IReadRepository<PostProject> projects, IReadRepository<WorkflowBinding> bindings,
    ProjectAccess access) : IQueryHandler<GetProjectWorkflowQuery, Result<BindingResolution>>
{
    public async ValueTask<Result<BindingResolution>> Handle(GetProjectWorkflowQuery query, CancellationToken ct)
    {
        var project = await projects.FirstOrDefaultAsync(new ProjectByIdSpec(query.Id), ct);
        if (project is null || !await access.CanSeeAsync(project, ct))
            return Result<BindingResolution>.NotFound(ProjectResults.NotFoundMessage(query.Id));

        if (project.PressId is { } press)
            return project.WorkflowDefinitionId is { } definition
                ? new BindingResolution(0, BindingKinds.Post, project.PostKind, project.SectionId, Guid.Empty, definition,
                    project.WorkflowDefinitionVersion, project.EndsAt, press)
                : Result<BindingResolution>.Conflict(ProjectViews.NoWorkflowChosen);

        // The project's stored Section path follows unit moves, so Organization is not asked.
        var candidates = await bindings.ListAsync(new BindingsOfKindSpec(BindingKind.Post, project.PostKind), ct);
        return WorkflowBinding.Nearest(candidates, project.SectionPath) is { } binding
            ? BindingResolution.Of(binding, project.SectionId)
            : Result<BindingResolution>.Conflict(ProjectViews.MissingBinding(project));
    }
}
