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
        new(Manage, "Set up the newsroom: the workflow bindings of the units it is granted on, and the units below them; on a press (press:{id}), that press's post workflows and their default. Tenant-wide it also covers the post workflows of every press, the system default, the routing rules and rebuilding the workload."),
        new(Workflow, "For the workflow service: read post projects and their proposals, report each project's state, and ask which workflow, unit and workload apply. Grant it tenant-wide.")
    ];
}
