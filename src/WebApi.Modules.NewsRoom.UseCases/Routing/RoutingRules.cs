using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.RoutingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

/// <summary>A routing rule: a content kind (or <c>*</c>) goes to a unit or to a unit with a tag.</summary>
public sealed record RoutingRuleDto(int Id, string ContentKind, Guid? UnitId, string? UnitTag, int Order, string UpdatedBy,
    DateTimeOffset UpdatedAt, int Version)
{
    public static RoutingRuleDto From(RoutingRule r) =>
        new(r.Id, r.ContentKind, r.UnitId, r.UnitTag, r.Order, r.UpdatedBy, r.UpdatedAt, r.Version);
}

/// <summary>Every rule, in the order they are tried.</summary>
public sealed record ListRoutingRulesQuery : IQuery<Result<IReadOnlyList<RoutingRuleDto>>>;

public sealed record CreateRoutingRuleCommand(string? ContentKind, Guid? UnitId, string? UnitTag, int Order)
    : ICommand<Result<RoutingRuleDto>>;

public sealed record UpdateRoutingRuleCommand(int Id, int Version, string? ContentKind, Guid? UnitId, string? UnitTag, int Order)
    : ICommand<Result<RoutingRuleDto>>;

public sealed record DeleteRoutingRuleCommand(int Id, int Version) : ICommand<Result>;

/// <summary>Routing is the newsroom's as a whole, so changing it needs a tenant-wide grant.</summary>
public static class TenantManagement
{
    public static async Task<Result> RequireTenantManagerAsync(this ProposalAccess access, CancellationToken ct) =>
        access.UserId is null
            ? Result.Unauthorized("Sign in first.")
            : await access.UnitIdsAsync(NewsRoomPermissions.Manage, ct) is null
                ? Result.Success()
                : Result.Forbidden($"This needs {NewsRoomPermissions.Manage} tenant-wide.");
}

public sealed class ListRoutingRulesHandler(IReadRepository<RoutingRule> rules, ProposalAccess access)
    : IQueryHandler<ListRoutingRulesQuery, Result<IReadOnlyList<RoutingRuleDto>>>
{
    public async ValueTask<Result<IReadOnlyList<RoutingRuleDto>>> Handle(ListRoutingRulesQuery query, CancellationToken ct)
    {
        var allowed = await access.RequireTenantManagerAsync(ct);
        if (!allowed.IsSuccess) return allowed.As<IReadOnlyList<RoutingRuleDto>>();
        var all = await rules.ListAsync(new RoutingRulesSpec(), ct);
        return Result.Success<IReadOnlyList<RoutingRuleDto>>([.. all.Select(RoutingRuleDto.From)]);
    }
}

public sealed class CreateRoutingRuleHandler(IRepository<RoutingRule> rules, ProposalAccess access, IUnitLookup units,
    TimeProvider clock, ILogger<CreateRoutingRuleHandler> log) : ICommandHandler<CreateRoutingRuleCommand, Result<RoutingRuleDto>>
{
    public async ValueTask<Result<RoutingRuleDto>> Handle(CreateRoutingRuleCommand command, CancellationToken ct)
    {
        var allowed = await access.RequireTenantManagerAsync(ct);
        if (!allowed.IsSuccess) return allowed.As<RoutingRuleDto>();

        RoutingRule rule;
        try
        {
            rule = RoutingRule.Create(command.ContentKind ?? "", command.UnitId, command.UnitTag, command.Order, access.UserId!,
                clock.GetUtcNow());
        }
        catch (DomainException e)
        {
            return Result<RoutingRuleDto>.Invalid(new ValidationError("rule", e.Message));
        }

        if (rule.UnitId is { } unitId)
        {
            var unit = await units.RequireUnitAsync(unitId, "unitId", log, ct);
            if (!unit.IsSuccess) return unit.As<RoutingRuleDto>();
        }
        if ((await rules.ListAsync(new RoutingRulesSpec(), ct)).Any(r => r.SameAs(rule.ContentKind, rule.UnitId, rule.UnitTag)))
            return Result<RoutingRuleDto>.Conflict("That rule already exists.");

        await rules.AddAsync(rule, ct);
        return RoutingRuleDto.From(rule);
    }
}

public sealed class UpdateRoutingRuleHandler(IRepository<RoutingRule> rules, ProposalAccess access, IUnitLookup units,
    TimeProvider clock, ILogger<UpdateRoutingRuleHandler> log) : ICommandHandler<UpdateRoutingRuleCommand, Result<RoutingRuleDto>>
{
    public async ValueTask<Result<RoutingRuleDto>> Handle(UpdateRoutingRuleCommand command, CancellationToken ct)
    {
        var loaded = await rules.ChangeableAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(RoutingRuleDto)!);
        var rule = loaded.Value;

        // Checked on a copy first: an invalid or duplicate change must leave the tracked rule alone.
        RoutingRule wanted;
        try
        {
            wanted = RoutingRule.Create(command.ContentKind ?? "", command.UnitId, command.UnitTag, command.Order, access.UserId!,
                clock.GetUtcNow());
        }
        catch (DomainException e)
        {
            return Result<RoutingRuleDto>.Invalid(new ValidationError("rule", e.Message));
        }

        if (wanted.UnitId is { } unitId && unitId != rule.UnitId)
        {
            var unit = await units.RequireUnitAsync(unitId, "unitId", log, ct);
            if (!unit.IsSuccess) return unit.As<RoutingRuleDto>();
        }
        if ((await rules.ListAsync(new RoutingRulesSpec(), ct)).Any(r => r.Id != rule.Id
                && r.SameAs(wanted.ContentKind, wanted.UnitId, wanted.UnitTag)))
            return Result<RoutingRuleDto>.Conflict("That rule already exists.");

        rule.Set(wanted.ContentKind, wanted.UnitId, wanted.UnitTag, wanted.Order, access.UserId!, clock.GetUtcNow());
        await rules.UpdateAsync(rule, ct);
        return RoutingRuleDto.From(rule);
    }
}

public sealed class DeleteRoutingRuleHandler(IRepository<RoutingRule> rules, ProposalAccess access)
    : ICommandHandler<DeleteRoutingRuleCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteRoutingRuleCommand command, CancellationToken ct)
    {
        var loaded = await rules.ChangeableAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.WithoutValue();
        await rules.DeleteAsync(loaded.Value, ct);
        return Result.Success();
    }
}

internal static class RoutingRuleLoading
{
    public static async Task<Result<RoutingRule>> ChangeableAsync(this IRepository<RoutingRule> rules, ProposalAccess access, int id,
        int version, CancellationToken ct)
    {
        var allowed = await access.RequireTenantManagerAsync(ct);
        if (!allowed.IsSuccess) return allowed.As<RoutingRule>();
        var rule = await rules.FirstOrDefaultAsync(new RoutingRuleByIdSpec(id), ct);
        if (rule is null) return Result<RoutingRule>.NotFound($"Routing rule {id} was not found.");
        return rule.Version == version
            ? rule
            : Result<RoutingRule>.Conflict($"Routing rule {id} is at version {rule.Version}, not {version}; reload it and try again.");
    }
}
