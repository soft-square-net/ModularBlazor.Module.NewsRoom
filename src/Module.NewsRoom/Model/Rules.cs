namespace soft.square.net.Module.NewsRoom.Model;

/// <summary>The permissions of the API (NewsRoomPermissions on the server).</summary>
public static class Perms
{
    public const string Propose = "newsroom.propose";
    public const string Moderate = "newsroom.moderate";
    public const string Projects = "newsroom.projects";
    public const string Manage = "newsroom.manage";
    public const string Workflow = "newsroom.workflow";

    /// <summary>Whoever holds one of these on a unit may open its live board.</summary>
    public static IReadOnlyList<string> Board { get; } = [Moderate, Projects, Workflow, Manage];
}

/// <summary>Where one permission is held.</summary>
public sealed record Reach(string Permission, bool TenantWide, IReadOnlyList<Guid> UnitIds, IReadOnlyList<string>? PressIds = null);

/// <summary>
/// The caller and where they hold each permission (GET /api/newsroom/access/mine). It only decides what the pages show:
/// the API checks every call itself.
/// </summary>
public sealed class Access(string userId, IEnumerable<Reach> reaches)
{
    private readonly Dictionary<string, Reach> _reaches = reaches.ToDictionary(r => r.Permission, StringComparer.Ordinal);

    public static Access None { get; } = new("", []);

    public string UserId { get; } = userId;

    /// <summary>Whether the permission is held tenant-wide or on some unit; a grant on a press alone does not count.</summary>
    public bool Anywhere(string permission) =>
        _reaches.GetValueOrDefault(permission) is { } reach && (reach.TenantWide || reach.UnitIds.Count > 0);

    /// <summary>The presses it is held on (given for newsroom.manage only).</summary>
    public IReadOnlyList<string> Presses(string permission) => _reaches.GetValueOrDefault(permission)?.PressIds ?? [];

    /// <summary>Whether the post workflows page has anything for this reader.</summary>
    public bool ManagesWorkflows => TenantWide(Perms.Manage) || Presses(Perms.Manage).Count > 0;

    public bool TenantWide(string permission) => _reaches.GetValueOrDefault(permission)?.TenantWide == true;

    /// <summary>Whether the permission covers the unit with this path: a grant covers the unit and all below it.</summary>
    public bool On(string permission, string? unitPath)
    {
        if (_reaches.GetValueOrDefault(permission) is not { } reach) return false;
        if (reach.TenantWide) return true;
        if (string.IsNullOrEmpty(unitPath)) return false;
        var path = unitPath.Split('/', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return reach.UnitIds.Any(id => path.Contains(id.ToString("N")));
    }

    /// <summary>
    /// Whether asking the workflow service again is offered. For a project from before the workflow list
    /// (<paramref name="pressId"/> null): whoever manages some unit's bindings. Else whoever manages the list its
    /// workflow came from.
    /// </summary>
    public bool MayAskForWorkflow(string? pressId, bool forEveryPress) =>
        pressId is null
            ? Anywhere(Perms.Manage)
            : TenantWide(Perms.Manage) || (!forEveryPress && Presses(Perms.Manage).Contains(pressId, StringComparer.Ordinal));

    /// <summary>The units a picker offers for a permission.</summary>
    public IEnumerable<UnitEntry> Units(string permission, IEnumerable<UnitEntry> units) =>
        units.Where(u => u.InTenant && On(permission, u.Path));

    /// <summary>
    /// The live boards to join for everything the caller may follow: the units they hold a board permission on, or, with a
    /// tenant-wide one, the tenant's top units. A board hears of its unit and every unit below it.
    /// </summary>
    public IReadOnlyList<Guid> Boards(IReadOnlyList<UnitEntry> units)
    {
        if (Perms.Board.Any(TenantWide))
        {
            var own = units.Where(u => u.InTenant).ToList();
            var ids = own.Select(u => u.Id).ToHashSet();
            return [.. own.Where(u => u.ParentId is not { } parent || !ids.Contains(parent)).Select(u => u.Id)];
        }
        return [.. Perms.Board.SelectMany(p => _reaches.GetValueOrDefault(p)?.UnitIds ?? []).Distinct()];
    }
}

/// <summary>What the pages offer on a proposal.</summary>
public sealed record ProposalActions(bool CanEdit, bool CanDelete, bool CanDecide)
{
    public static ProposalActions For(string state, string authorId, string unitPath, Access access)
    {
        var author = access.UserId.Length > 0 && authorId == access.UserId && access.Anywhere(Perms.Propose);
        return new ProposalActions(
            CanEdit: author && state is "Draft" or "Returned",
            CanDelete: author && state == "Draft",
            CanDecide: state == "Submitted" && access.On(Perms.Moderate, unitPath));
    }
}

/// <summary>One link back from a proposal's page. <paramref name="Title"/> is an English text key.</summary>
public sealed record BackLink(string Href, string Title);

/// <summary>
/// A proposal has two addresses: its author's, under "My proposals", and the moderator's, under the moderation queue. The
/// menu marks the entry whose address starts the page's, so the address says which of the two the reader came to.
/// </summary>
public static class ProposalPaths
{
    public const string Mine = "newsroom/proposals";
    public const string Queue = "newsroom/queue";

    public static string InQueue(int id) => $"{Queue}/{id}";

    /// <summary>Whether this reader reads it as its moderator: someone else's proposal, of a unit they moderate.</summary>
    public static bool Moderates(string authorId, string unitPath, Access access) =>
        authorId != access.UserId && access.On(Perms.Moderate, unitPath);

    /// <summary>Where a link to a proposal leads this reader.</summary>
    public static string Of(int id, string authorId, string unitPath, Access access) =>
        Moderates(authorId, unitPath, access) ? InQueue(id) : $"{Mine}/{id}";

    /// <summary>
    /// The links back from a proposal's page. At the moderator's address: the queue only. Otherwise "My proposals" for
    /// whoever can propose, the queue for a moderator, and the post projects for someone who is neither.
    /// </summary>
    public static IReadOnlyList<BackLink> Back(bool fromQueue, Access access)
    {
        var queue = new BackLink(Queue, "Moderation queue");
        var moderator = access.Anywhere(Perms.Moderate);
        if (fromQueue && moderator) return [queue];
        List<BackLink> links = [];
        if (access.Anywhere(Perms.Propose)) links.Add(new BackLink(Mine, "My proposals"));
        if (moderator) links.Add(queue);
        if (links.Count == 0) links.Add(new BackLink("newsroom/projects", "Post projects"));
        return links;
    }
}

/// <summary>What the pages offer on a post project. Project moderators moderate the <b>proposal's</b> unit.</summary>
public sealed record ProjectActions(bool CanFix, bool CanKill, bool CanDraft, bool CanAbandonEarlier)
{
    /// <summary>
    /// Whether the project still waits for a workflow to report on it: approved, with its draft post, and bound to one.
    /// </summary>
    public static bool AwaitsWorkflow(string state, bool hasPost, string? setupError) =>
        state == "Approved" && hasPost && setupError is null;

    /// <summary>
    /// Whether the project page, refused a project (403, or 404 for one the reader may not see), says where the reader's
    /// work is instead: "My work" links every member of a project's unit to that page, with or without the right to read it.
    /// </summary>
    public static bool IsClosedToReader(int status) => status is 403 or 404;

    public static ProjectActions For(string state, bool hasPost, bool draftPending, string proposalUnitPath, Access access)
    {
        var moderator = access.On(Perms.Moderate, proposalUnitPath);
        var final = state is "Published" or "Killed";
        var canDraft = moderator && !hasPost && state == "Approved";
        return new ProjectActions(
            CanFix: moderator && !draftPending && (state == "NeedsModeration" || (state == "Approved" && !hasPost)),
            CanKill: moderator && !final,
            CanDraft: canDraft,
            CanAbandonEarlier: canDraft && draftPending);
    }
}

/// <summary>The categories chosen for a post: of one press, the primary one first.</summary>
/// <summary>A post's categories and the press they are of (null: not known yet; the server works it out when it can).</summary>
public sealed record PressChoice(string? Press, List<string> Ids);

public static class CategoryChoice
{
    public static List<string> MakePrimary(IReadOnlyList<string> chosen, string id) =>
        chosen.Contains(id) ? [id, .. chosen.Where(c => c != id)] : [.. chosen];

    /// <summary>
    /// What a new post line starts with: the proposal's suggestions that exist, in one press: of the presses that have the
    /// first one, the one that has the most of them (the first such). With no category list to check them against, the
    /// suggestions as they are, the press left to the server.
    /// </summary>
    public static PressChoice FromSuggestions(IReadOnlyList<string> suggested, Func<string, IReadOnlyList<string>> pressesOf,
        bool listRead)
    {
        if (!listRead) return new(null, [.. suggested]);
        var known = suggested.Where(c => pressesOf(c).Count > 0).Distinct(StringComparer.Ordinal).ToList();
        if (known.Count == 0) return new(null, []);
        var press = pressesOf(known[0]).OrderByDescending(p => known.Count(c => pressesOf(c).Contains(p))).First();
        return new(press, [.. known.Where(c => pressesOf(c).Contains(press))]);
    }
}
