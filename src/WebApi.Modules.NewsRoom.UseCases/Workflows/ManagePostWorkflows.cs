using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workflows;

/// <summary>
/// A listed workflow. <see cref="PressId"/> null: for every press. <see cref="DefinitionVersion"/> is null, and
/// <see cref="NeedsReview"/> true, on an entry converted from a unit binding that nobody has checked yet: no post can
/// choose it. <see cref="CanChange"/> says whether the caller may change it.
/// </summary>
public sealed record PostWorkflowDto(int Id, string PostKind, string? PressId, string DefinitionId, int? DefinitionVersion,
    string Name, string? NameAr, bool IsDefault, bool NeedsReview, bool CanChange, string UpdatedBy, DateTimeOffset UpdatedAt,
    int Version)
{
    public static string? PressOrNull(string pressId) => pressId == PostWorkflow.SystemPress ? null : pressId;

    public static PostWorkflowDto From(PostWorkflow w, bool canChange) =>
        new(w.Id, w.PostKind, PressOrNull(w.PressId), w.DefinitionId, w.DefinitionVersion, w.Name, w.NameAr, w.IsDefault,
            w.NeedsReview, canChange, w.UpdatedBy, w.UpdatedAt, w.Version);
}

/// <summary>Where the caller manages workflows, and the entries they may read there.</summary>
public sealed record PostWorkflowList(bool ManagesAll, IReadOnlyList<string> ManagedPresses, IReadOnlyList<PostWorkflowDto> Items);

/// <summary>One workflow a moderator may choose for a post.</summary>
public sealed record WorkflowOptionDto(int Id, string Name, string? NameAr, string? PressId, string DefinitionId,
    int DefinitionVersion);

/// <summary>What a post of a kind and press may run; <see cref="DefaultId"/> is the preselected one, when there is one.</summary>
public sealed record WorkflowOptionsDto(string PostKind, string PressId, int? DefaultId, IReadOnlyList<WorkflowOptionDto> Items);

public sealed record ListPostWorkflowsQuery(string? PostKind = null) : IQuery<Result<PostWorkflowList>>;

public sealed record GetWorkflowOptionsQuery(string? PostKind, string? PressId) : IQuery<Result<WorkflowOptionsDto>>;

public sealed record CreatePostWorkflowCommand(string? PostKind, string? PressId, string? DefinitionId, int? DefinitionVersion,
    string? Name, string? NameAr, bool IsDefault) : ICommand<Result<PostWorkflowDto>>;

public sealed record UpdatePostWorkflowCommand(int Id, int Version, string? DefinitionId, int? DefinitionVersion, string? Name,
    string? NameAr, bool IsDefault) : ICommand<Result<PostWorkflowDto>>;

public sealed record DeletePostWorkflowCommand(int Id, int Version) : ICommand<Result>;

public sealed class ListPostWorkflowsHandler(IReadRepository<PostWorkflow> workflows, PostWorkflowAccess access)
    : IQueryHandler<ListPostWorkflowsQuery, Result<PostWorkflowList>>
{
    public async ValueTask<Result<PostWorkflowList>> Handle(ListPostWorkflowsQuery query, CancellationToken ct)
    {
        if (access.UserId is null) return Result<PostWorkflowList>.Unauthorized("Sign in first.");
        var managed = await access.ManagedAsync(ct);
        var found = await workflows.ListAsync(
            new PostWorkflowListSpec(string.IsNullOrWhiteSpace(query.PostKind) ? null : query.PostKind.Trim()), ct);
        return new PostWorkflowList(managed.Tenant, [.. managed.Presses.Order(StringComparer.Ordinal)],
        [
            .. found.Where(w => managed.CanSee(w.PressId)).Select(w => PostWorkflowDto.From(w, managed.CanChange(w.PressId)))
        ]);
    }
}

public sealed class GetWorkflowOptionsHandler(PostWorkflowChoices choices, PostWorkflowAccess access)
    : IQueryHandler<GetWorkflowOptionsQuery, Result<WorkflowOptionsDto>>
{
    public async ValueTask<Result<WorkflowOptionsDto>> Handle(GetWorkflowOptionsQuery query, CancellationToken ct)
    {
        if (access.UserId is null) return Result<WorkflowOptionsDto>.Unauthorized("Sign in first.");
        var kind = query.PostKind?.Trim() ?? "";
        var press = query.PressId?.Trim() ?? "";
        if (kind.Length is 0 or > PostWorkflow.PostKindMaxLength)
            return Result<WorkflowOptionsDto>.Invalid(new ValidationError("postKind", "Name the post kind."));
        if (press.Length is 0 or > PostWorkflow.PressIdMaxLength || press == PostWorkflow.SystemPress)
            return Result<WorkflowOptionsDto>.Invalid(new ValidationError("pressId", "Name the press."));

        var found = await choices.ForAsync(kind, press, ct);
        return new WorkflowOptionsDto(kind, press, PostWorkflow.DefaultFor(found, kind, press)?.Id,
        [
            .. found.OrderBy(w => w.Name, StringComparer.CurrentCulture).ThenBy(w => w.Id)
                .Select(w => new WorkflowOptionDto(w.Id, w.Name, w.NameAr, PostWorkflowDto.PressOrNull(w.PressId), w.DefinitionId,
                    w.DefinitionVersion!.Value))
        ]);
    }
}

public sealed class CreatePostWorkflowHandler(IRepository<PostWorkflow> workflows, PostWorkflowAccess access,
    IContentPosts content, ITenantContext tenant, TimeProvider clock, ILogger<CreatePostWorkflowHandler> log)
    : ICommandHandler<CreatePostWorkflowCommand, Result<PostWorkflowDto>>
{
    public async ValueTask<Result<PostWorkflowDto>> Handle(CreatePostWorkflowCommand command, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<PostWorkflowDto>.Unauthorized("Sign in first.");
        var now = clock.GetUtcNow();
        PostWorkflow workflow;
        try
        {
            workflow = PostWorkflow.Create(command.PostKind ?? "", command.PressId, command.DefinitionId ?? "",
                command.DefinitionVersion, command.Name ?? "", command.NameAr, me, now);
        }
        catch (DomainException e)
        {
            return Result<PostWorkflowDto>.Invalid(new ValidationError("workflow", e.Message));
        }

        var managed = await access.ManagedAsync(ct);
        if (!managed.CanChange(workflow.PressId))
            return Result<PostWorkflowDto>.Forbidden(PostWorkflowRules.Needs(workflow.PressId));
        if (!workflow.IsSystem && await PostWorkflowRules.UnknownPressAsync(content, workflow.PressId, log, ct) is { } bad)
            return bad;

        var existing = await workflows.ListAsync(new PostWorkflowsOfKindSpec(workflow.PostKind), ct);
        if (PostWorkflowRules.Listed(existing, workflow) is { } twice) return twice;
        if (command.IsDefault) PostWorkflowRules.SetDefault(workflow, existing, tenant.TenantId!, me, now);

        // One save: the entry that was the default loses the mark with it.
        await workflows.AddAsync(workflow, ct);
        return PostWorkflowDto.From(workflow, true);
    }
}

public sealed class UpdatePostWorkflowHandler(IRepository<PostWorkflow> workflows, PostWorkflowAccess access, TimeProvider clock)
    : ICommandHandler<UpdatePostWorkflowCommand, Result<PostWorkflowDto>>
{
    public async ValueTask<Result<PostWorkflowDto>> Handle(UpdatePostWorkflowCommand command, CancellationToken ct)
    {
        var loaded = await workflows.ChangeableAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(PostWorkflowDto)!);
        var workflow = loaded.Value;
        var me = access.UserId!;
        var now = clock.GetUtcNow();
        try
        {
            workflow.Set(command.DefinitionId ?? "", command.DefinitionVersion, command.Name ?? "", command.NameAr, me, now);
        }
        catch (DomainException e)
        {
            return Result<PostWorkflowDto>.Invalid(new ValidationError("workflow", e.Message));
        }

        var existing = await workflows.ListAsync(new PostWorkflowsOfKindSpec(workflow.PostKind), ct);
        if (PostWorkflowRules.Listed(existing, workflow) is { } twice) return twice;
        if (command.IsDefault) PostWorkflowRules.SetDefault(workflow, existing, workflow.TenantId, me, now);
        else workflow.ClearDefault(me, now);
        await workflows.UpdateAsync(workflow, ct);
        return PostWorkflowDto.From(workflow, true);
    }
}

public sealed class DeletePostWorkflowHandler(IRepository<PostWorkflow> workflows, PostWorkflowAccess access)
    : ICommandHandler<DeletePostWorkflowCommand, Result>
{
    public async ValueTask<Result> Handle(DeletePostWorkflowCommand command, CancellationToken ct)
    {
        var loaded = await workflows.ChangeableAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.WithoutValue();
        await workflows.DeleteAsync(loaded.Value, ct);
        return Result.Success();
    }
}

internal static class PostWorkflowRules
{
    public static string Needs(string pressId) => pressId == PostWorkflow.SystemPress
        ? $"A workflow for every press needs {NewsRoomPermissions.Manage} for the whole tenant."
        : $"This needs {NewsRoomPermissions.Manage} on press:{pressId}, or for the whole tenant.";

    /// <summary>
    /// An entry the caller may change, at <paramref name="version"/>: 404 when it does not exist or they may not read it,
    /// 403 when they only read it.
    /// </summary>
    public static async Task<Result<PostWorkflow>> ChangeableAsync(this IRepository<PostWorkflow> workflows,
        PostWorkflowAccess access, int id, int version, CancellationToken ct)
    {
        if (access.UserId is null) return Result<PostWorkflow>.Unauthorized("Sign in first.");
        var managed = await access.ManagedAsync(ct);
        var workflow = await workflows.FirstOrDefaultAsync(new PostWorkflowByIdSpec(id), ct);
        if (workflow is null || !managed.CanSee(workflow.PressId))
            return Result<PostWorkflow>.NotFound($"Workflow {id} was not found.");
        if (!managed.CanChange(workflow.PressId)) return Result<PostWorkflow>.Forbidden(Needs(workflow.PressId));
        return workflow.Version == version
            ? workflow
            : Result<PostWorkflow>.Conflict($"Workflow {id} is at version {workflow.Version}, not {version}; reload it and try again.");
    }

    /// <summary>409 when the kind and scope already list this version of the definition.</summary>
    public static Result<PostWorkflowDto>? Listed(IEnumerable<PostWorkflow> ofKind, PostWorkflow workflow) =>
        ofKind.Any(w => w.Id != workflow.Id && w.PressId == workflow.PressId && w.DefinitionId == workflow.DefinitionId
                        && w.DefinitionVersion == workflow.DefinitionVersion)
            ? Result<PostWorkflowDto>.Conflict(
                $"Version {workflow.DefinitionVersion} of '{workflow.DefinitionId}' is already listed for this post kind there.")
            : null;

    public static void SetDefault(PostWorkflow workflow, IEnumerable<PostWorkflow> ofKind, string tenantId, string by,
        DateTimeOffset now)
    {
        foreach (var other in ofKind.Where(w => w.Id != workflow.Id && w.PressId == workflow.PressId)) other.ClearDefault(by, now);
        workflow.MakeDefault(tenantId, by, now);
    }

    /// <summary>Null when Content has a category in the press, so posts can be of it.</summary>
    public static async Task<Result<PostWorkflowDto>?> UnknownPressAsync(IContentPosts content, string pressId, ILogger log,
        CancellationToken ct)
    {
        try
        {
            return (await content.CategoriesAsync(ct)).Any(c => c.PressId == pressId)
                ? null
                : Result<PostWorkflowDto>.Invalid(new ValidationError("pressId", $"Content has no category in a press '{pressId}'."));
        }
        catch (Exception e) when (e is ContentRefusedException or ContentUnavailableException)
        {
            log.LogWarning(e, "The press {Press} could not be checked: {Reason}", pressId, e.Message);
            return Result<PostWorkflowDto>.Unavailable($"The press could not be checked ({e.Message}); try again later.");
        }
    }
}
