namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases;

/// <summary>
/// The module's permissions, declared in the manifest (the host refuses endpoints that require undeclared ones). A grant
/// is tenant-wide or on a unit scope (<c>unit:{id}</c>), which covers the unit and every unit below it. The endpoints only
/// require the permission in some scope; the use cases check it on the proposal's unit.
/// </summary>
public static class NewsRoomPermissions
{
    public const string Propose = "newsroom.propose";
    public const string Moderate = "newsroom.moderate";
    public const string Projects = "newsroom.projects";
    public const string Manage = "newsroom.manage";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Propose, "Write and submit proposals in the units it is granted on, and the units below them."),
        new(Moderate, "Return and cancel the submitted proposals of the units it is granted on, and the units below them."),
        new(Projects, "Follow the post projects of the units it is granted on, and the units below them (not used yet)."),
        new(Manage, "Set up the newsroom: workflow bindings and routing rules (not used yet).")
    ];
}
