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

    /// <summary>For the workflow's service client (<c>elsa-workflows</c>), granted tenant-wide.</summary>
    public const string Workflow = "newsroom.workflow";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Propose, "Write and submit proposals in the units it is granted on, and the units below them."),
        new(Moderate, "Approve, return and cancel the submitted proposals of the units it is granted on, and the units below them, and correct or kill the post projects they became."),
        new(Projects, "Follow the post projects of the units it is granted on, and the units below them."),
        new(Manage, "Set up the newsroom: workflow bindings and routing rules (not used yet)."),
        new(Workflow, "For the workflow service: read post projects and their proposals, and report each project's state. Grant it tenant-wide.")
    ];
}
