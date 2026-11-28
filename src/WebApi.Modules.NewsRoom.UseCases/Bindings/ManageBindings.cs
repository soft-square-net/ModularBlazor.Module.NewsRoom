using Microsoft.Extensions.Logging;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

/// <summary>The bindings of the units the caller manages.</summary>
public sealed record ListBindingsQuery(string? KindType = null, string? Kind = null, Guid? UnitId = null)
    : IQuery<Result<IReadOnlyList<BindingDto>>>;

/// <summary>Binds a kind to a workflow on a unit, for it and the units below that have no binding of their own.</summary>
public sealed record CreateBindingCommand(string? KindType, string? Kind, Guid UnitId, string? DefinitionId, int? DefinitionVersion)
    : ICommand<Result<BindingDto>>;

public sealed record UpdateBindingCommand(int Id, int Version, string? DefinitionId, int? DefinitionVersion)
    : ICommand<Result<BindingDto>>;

public sealed record DeleteBindingCommand(int Id, int Version) : ICommand<Result>;

public sealed class ListBindingsHandler(IReadRepository<WorkflowBinding> bindings, ProposalAccess access)
    : IQueryHandler<ListBindingsQuery, Result<IReadOnlyList<BindingDto>>>
{
    public async ValueTask<Result<IReadOnlyList<BindingDto>>> Handle(ListBindingsQuery query, CancellationToken ct)
    {
        if (access.UserId is null) return Result<IReadOnlyList<BindingDto>>.Unauthorized("Sign in first.");
        BindingKind? type = null;
        if (!string.IsNullOrWhiteSpace(query.KindType))
        {
            type = BindingKinds.Parse(query.KindType);
            if (type is null) return Result<IReadOnlyList<BindingDto>>.Invalid(BindingKinds.Invalid);
        }

        var found = await bindings.ListAsync(new BindingListSpec(type, string.IsNullOrWhiteSpace(query.Kind) ? null : query.Kind.Trim(),
            query.UnitId is { } unit ? UnitPaths.Id(unit) : null), ct);
        // Few rows (kinds times units), so who may see each is filtered here.
        var managed = await access.UnitIdsAsync(NewsRoomPermissions.Manage, ct);
        return Result.Success<IReadOnlyList<BindingDto>>(
        [
            .. found.Where(b => managed is null || managed.Any(id => b.UnitPath.Contains(id, StringComparison.OrdinalIgnoreCase)))
                .Select(BindingDto.From)
        ]);
    }
}

public sealed class CreateBindingHandler(IRepository<WorkflowBinding> bindings, IReadRepository<PostProject> projects,
    ProposalAccess access, IUnitLookup units, BindingAnnouncer announcer, TimeProvider clock, ILogger<CreateBindingHandler> log)
    : ICommandHandler<CreateBindingCommand, Result<BindingDto>>
{
    public async ValueTask<Result<BindingDto>> Handle(CreateBindingCommand command, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<BindingDto>.Unauthorized("Sign in first.");
        if (BindingKinds.Parse(command.KindType) is not { } type) return Result<BindingDto>.Invalid(BindingKinds.Invalid);

        var unit = await units.RequireUnitAsync(command.UnitId, "unitId", log, ct);
        if (!unit.IsSuccess) return unit.As<BindingDto>();
        var allowed = await access.RequireAsync(NewsRoomPermissions.Manage, unit.Value.Id, unit.Value.Path, ct);
        if (!allowed.IsSuccess) return allowed.As<BindingDto>();

        WorkflowBinding binding;
        try
        {
            binding = WorkflowBinding.Create(type, command.Kind ?? "", unit.Value.Id, unit.Value.Path, command.DefinitionId ?? "",
                command.DefinitionVersion, me, clock.GetUtcNow());
        }
        catch (DomainException e)
        {
            return Result<BindingDto>.Invalid(new ValidationError("binding", e.Message));
        }

        var existing = await bindings.ListAsync(new BindingsOfKindSpec(type, binding.Kind), ct);
        if (existing.Any(b => b.UnitId == binding.UnitId))
            return Result<BindingDto>.Conflict(
                $"The {BindingKinds.Name(type)} kind '{binding.Kind}' already has a binding on unit {UnitPaths.Id(binding.UnitId)}.");

        if (type == BindingKind.Post)
        {
            var waiting = await projects.ListAsync(new ProjectsAwaitingWorkflowSpec(binding.Kind, UnitPaths.Id(binding.UnitId)), ct);
            announcer.Announce(waiting.Select(p => (p, p.SectionPath, p.SectionPath)), existing, [.. existing, binding]);
        }

        // Saves the binding and the events' outbox rows together.
        await bindings.AddAsync(binding, ct);
        return BindingDto.From(binding);
    }
}

public sealed class UpdateBindingHandler(IRepository<WorkflowBinding> bindings, ProposalAccess access, TimeProvider clock)
    : ICommandHandler<UpdateBindingCommand, Result<BindingDto>>
{
    public async ValueTask<Result<BindingDto>> Handle(UpdateBindingCommand command, CancellationToken ct)
    {
        var loaded = await bindings.ManagedAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(BindingDto)!);
        try
        {
            loaded.Value.Set(command.DefinitionId ?? "", command.DefinitionVersion, access.UserId!, clock.GetUtcNow());
        }
        catch (DomainException e)
        {
            return Result<BindingDto>.Invalid(new ValidationError("binding", e.Message));
        }
        await bindings.UpdateAsync(loaded.Value, ct);
        return BindingDto.From(loaded.Value);
    }
}

public sealed class DeleteBindingHandler(IRepository<WorkflowBinding> bindings, ProposalAccess access)
    : ICommandHandler<DeleteBindingCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteBindingCommand command, CancellationToken ct)
    {
        var loaded = await bindings.ManagedAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.WithoutValue();
        await bindings.DeleteAsync(loaded.Value, ct);
        return Result.Success();
    }
}

internal static class BindingLoading
{
    /// <summary>A binding the caller may change, at <paramref name="version"/>.</summary>
    public static async Task<Result<WorkflowBinding>> ManagedAsync(this IRepository<WorkflowBinding> bindings, ProposalAccess access,
        int id, int version, CancellationToken ct)
    {
        if (access.UserId is null) return Result<WorkflowBinding>.Unauthorized("Sign in first.");
        var binding = await bindings.FirstOrDefaultAsync(new BindingByIdSpec(id), ct);
        if (binding is null) return Result<WorkflowBinding>.NotFound($"Binding {id} was not found.");
        var allowed = await access.RequireAsync(NewsRoomPermissions.Manage, binding.UnitId, binding.UnitPath, ct);
        if (!allowed.IsSuccess) return allowed.As<WorkflowBinding>();
        return binding.Version == version
            ? binding
            : Result<WorkflowBinding>.Conflict($"Binding {id} is at version {binding.Version}, not {version}; reload it and try again.");
    }
}
