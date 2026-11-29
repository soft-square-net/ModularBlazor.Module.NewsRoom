using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Bindings;

/// <summary>A workflow binding. <see cref="KindType"/> is <c>post</c> or <c>content</c>.</summary>
public sealed record BindingDto(int Id, string KindType, string Kind, Guid UnitId, string UnitPath, string DefinitionId,
    int? DefinitionVersion, string UpdatedBy, DateTimeOffset UpdatedAt, int Version)
{
    public static BindingDto From(WorkflowBinding b) =>
        new(b.Id, BindingKinds.Name(b.KindType), b.Kind, b.UnitId, b.UnitPath, b.DefinitionId, b.DefinitionVersion, b.UpdatedBy,
            b.UpdatedAt, b.Version);
}

/// <summary>
/// The workflow that applies: for a kind in a unit, the binding of the unit or of its nearest ancestor that has one;
/// <see cref="DefinitionVersion"/> null then means the latest published version.
/// <para>For a project whose workflow was chosen from the list, it is that choice, with the exact version, the post's
/// press (<see cref="PressId"/>) and when the post is due (<see cref="EndsAt"/>): <see cref="BindingId"/> is 0 and
/// <see cref="BoundUnitId"/> empty, as no binding is involved.</para>
/// </summary>
public sealed record BindingResolution(int BindingId, string KindType, string Kind, Guid UnitId, Guid BoundUnitId, string DefinitionId,
    int? DefinitionVersion, DateTimeOffset? EndsAt = null, string? PressId = null)
{
    public static BindingResolution Of(WorkflowBinding b, Guid unitId) =>
        new(b.Id, BindingKinds.Name(b.KindType), b.Kind, unitId, b.UnitId, b.DefinitionId, b.DefinitionVersion);
}

/// <summary>The binding kinds as the API writes them.</summary>
public static class BindingKinds
{
    public const string Post = "post";
    public const string Content = "content";

    public static string Name(BindingKind kind) => kind == BindingKind.Post ? Post : Content;

    public static BindingKind? Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        Post => BindingKind.Post,
        Content => BindingKind.Content,
        _ => null
    };

    public static ValidationError Invalid => new("kindType", $"A kind type is \"{Post}\" or \"{Content}\".");
}
