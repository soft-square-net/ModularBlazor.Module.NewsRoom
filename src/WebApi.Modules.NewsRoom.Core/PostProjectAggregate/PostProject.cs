using System.Security.Cryptography;
using System.Text;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;

/// <summary>
/// One post a proposal became, followed from approval to publication: NewsRoom's work item
/// (<c>newsroom:project:{id}</c>). Content owns the post itself; the project keeps its id, the kind, the Section that
/// produces it and the categories.
/// <para>The id is made here, not by the database, so the events of the save that creates it can name it.</para>
/// <para>The draft post is made in Content after the project is saved. While a request for it may be under way, or its
/// outcome is unknown, the project remembers who asked and since when (<see cref="DraftBy"/>,
/// <see cref="DraftStartedAt"/>). A retry repeats the request with the same <see cref="DraftKey"/>, so Content answers
/// with the post it already made.</para>
/// </summary>
public sealed class PostProject : AggregateRoot<Guid>, ITenantOwned
{
    public const int PostKindMaxLength = 64;
    public const int PostPublicIdMaxLength = 64;
    public const int ReasonMaxLength = Proposal.NoteMaxLength;
    public const int ErrorMaxLength = 1000;

    private PostProject() { } // EF Core

    public string TenantId { get; set; } = "";

    public int ProposalId { get; private set; }
    public string ProposalAuthorId { get; private set; } = "";

    /// <summary>The proposal's unit, whose moderators decide about the project.</summary>
    public Guid ProposalUnitId { get; private set; }
    public string ProposalUnitPath { get; private set; } = "";

    /// <summary>The proposal's title, which the draft post gets.</summary>
    public string Title { get; private set; } = "";

    /// <summary>A DynamicFields root post field key, such as <c>post.news</c>.</summary>
    public string PostKind { get; private set; } = "";

    /// <summary>The Section that produces the post. The workflow, not NewsRoom, puts the post in it.</summary>
    public Guid SectionId { get; private set; }
    public string SectionPath { get; private set; } = "";

    /// <summary>The post's categories (Content ids), one per line, the primary one first.</summary>
    public string CategoryList { get; private set; } = "";
    public IReadOnlyList<string> Categories => CategoryList.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public ProjectState State { get; private set; }

    /// <summary>1 at approval, plus one each time a moderator approves it again after NeedsModeration.</summary>
    public int ApprovalNumber { get; private set; }

    /// <summary>Why it is in its state, when whoever moved it said.</summary>
    public string? StateReason { get; private set; }

    public string ApprovedBy { get; private set; } = "";
    public DateTimeOffset ApprovedAt { get; private set; }
    public string? ApprovalNote { get; private set; }

    /// <summary>The draft post in Content; null until it is made.</summary>
    public int? PostId { get; private set; }
    public string? PostPublicId { get; private set; }

    /// <summary>Who asked Content for the draft, while the outcome is not known.</summary>
    public string? DraftBy { get; private set; }

    /// <summary>When the first request of unknown outcome was made: a post made since may be this project's.</summary>
    public DateTimeOffset? DraftStartedAt { get; private set; }

    /// <summary>
    /// The claimed requests carry <see cref="DraftKey"/>. False for a claim made before they did (an older version of this
    /// module): Content knows no key of it, so its post has to be searched for.
    /// </summary>
    public bool DraftKeyed { get; private set; }

    /// <summary>Until then a request may still be running, so no other one starts.</summary>
    public DateTimeOffset? DraftLeaseUntil { get; private set; }

    /// <summary>What went wrong the last time the draft was asked for; null once it exists.</summary>
    public string? DraftError { get; private set; }

    /// <summary>
    /// The press of the post, from its categories at approval. Null on a project approved before post workflows were
    /// chosen at approval: its workflow is still what its unit's binding says.
    /// </summary>
    public string? PressId { get; private set; }

    /// <summary>The listed workflow that was chosen. The entry may change or go: what runs is the copy below.</summary>
    public int? WorkflowId { get; private set; }

    public string? WorkflowDefinitionId { get; private set; }

    /// <summary>The exact version the workflow service starts.</summary>
    public int? WorkflowDefinitionVersion { get; private set; }

    public string? WorkflowName { get; private set; }
    public string? WorkflowNameAr { get; private set; }

    /// <summary>The chosen entry was one for every press, not the press's own: who may ask for its start again.</summary>
    public bool WorkflowIsSystem { get; private set; }

    /// <summary>When the whole post is due, fixed at approval: no task of its run is due later.</summary>
    public DateTimeOffset? EndsAt { get; private set; }

    /// <summary>
    /// The tenant and <see cref="PostId"/> together, set with the draft: unique, so a post is the draft of one project
    /// only, whose run it follows.
    /// </summary>
    public string? PostKey { get; private set; }

    /// <summary>The newest post version whose state event was applied: older ones arriving late are ignored.</summary>
    public int ContentStateVersion { get; private set; }

    /// <summary>
    /// The newest state event said the post is scheduled. A project that cannot follow it then (NeedsModeration) does as
    /// soon as it is approved again.
    /// </summary>
    public bool PostScheduled { get; private set; }

    /// <summary>The same for category events, which are ordered on their own.</summary>
    public int ContentCategoriesVersion { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Bumped by every change; a concurrency token.</summary>
    public int Version { get; private set; }

    /// <summary>A request for the draft has no known outcome yet.</summary>
    public bool DraftPending => PostId is null && DraftStartedAt is not null;

    public bool IsFinal => State is ProjectState.Published or ProjectState.Killed;

    /// <summary>One line of an approval.</summary>
    /// <param name="plan">Its press, chosen workflow and end time; null only for a project as it was before those.</param>
    public static PostProject Approve(Proposal proposal, string postKind, Guid sectionId, string sectionPath,
        IReadOnlyList<string> categories, string by, string? note, DateTimeOffset now, ProjectPlan? plan = null)
    {
        if (proposal.State != ProposalState.Approved) throw new DomainException("Only an approved proposal has projects.");
        var project = new PostProject
        {
            Id = Guid.CreateVersion7(now),
            ProposalId = proposal.Id,
            ProposalAuthorId = proposal.AuthorId,
            ProposalUnitId = proposal.UnitId,
            ProposalUnitPath = proposal.UnitPath,
            Title = proposal.Title!,
            State = ProjectState.Approved,
            ApprovalNumber = 1,
            ApprovedBy = by,
            ApprovedAt = now,
            ApprovalNote = Text(note),
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1
        };
        project.SetKind(postKind);
        project.SetSection(sectionId, sectionPath);
        project.SetCategories(categories);
        if (plan is not null)
        {
            project.SetPress(plan.PressId);
            project.SetWorkflow(plan.Workflow);
            project.EndsAt = plan.EndsAt;
        }
        project.Raise(new ProjectWasAssigned(project.Snapshot(), null));
        project.Raise(new ProjectStateWasChanged(project.Snapshot(), null, by, project.ApprovalNote, now));
        return project;
    }

    /// <summary>
    /// A moderator chooses the workflow of a project that was approved without one, because none was listed then. It is
    /// chosen once: a run cannot be swapped for another one. A wrong choice is answered by killing the project.
    /// </summary>
    public void ChooseWorkflow(ChosenWorkflow workflow, DateTimeOffset now)
    {
        if (PressId is null)
            throw new DomainException("This project was approved before workflows were chosen: its unit's binding says what runs.");
        if (State != ProjectState.Approved)
            throw new DomainException($"A workflow is chosen for an approved project; this one is {State}.");
        if (WorkflowDefinitionId is not null)
            throw new DomainException("The project already has its workflow, which cannot be changed.");
        SetWorkflow(workflow);
        Touch(now);
    }

    /// <summary>
    /// Claims the right to ask Content for the draft until <paramref name="lease"/> has passed. Returns true when an
    /// earlier request by the same user has no known outcome, so this one repeats it. Content gives a post only to the user
    /// who asked for it, so another user's retry needs <paramref name="abandonEarlier"/>: a statement that no post came of
    /// the earlier request.
    /// </summary>
    public bool BeginDraft(string by, DateTimeOffset now, TimeSpan lease, bool abandonEarlier)
    {
        if (PostId is not null) throw new DomainException("The project already has its draft post.");
        if (State != ProjectState.Approved) throw new DomainException($"A draft post is made for an approved project; this one is {State}.");
        if (DraftLeaseUntil > now) throw new DomainException("The draft post is already being asked for; try again in a moment.");
        var earlier = DraftStartedAt is not null && DraftBy == by;
        if (DraftStartedAt is not null && !earlier && !abandonEarlier)
            throw new DomainException(
                $"An earlier request for the draft, by user '{DraftBy}', has no known outcome. Ask that user to retry, which finds " +
                "the post if it was made; or, after checking in Content that it was not, retry with abandonEarlier.");

        DraftBy = by;
        if (!earlier)
        {
            DraftStartedAt = now;
            DraftKeyed = true;
        }
        DraftLeaseUntil = now + lease;
        Touch(now);
        return earlier;
    }

    /// <summary>
    /// Content's idempotency key for the claimed request: the same for every repeat, another one whenever a new post is
    /// wanted. That is per project, per approval, and per moderator, since another moderator who abandons an earlier request
    /// asks for a new post (Content answers 409 to a user who repeats another user's key). The moderator's id is hashed,
    /// which keeps the key within Content's 200 characters.
    /// </summary>
    public string DraftKey() =>
        DraftBy is { } by
            ? $"newsroom:project:{Id:N}:{ApprovalNumber}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(by)))}"
            : throw new DomainException("No request for the draft post is claimed.");

    /// <summary>Content certainly made no post: the next request starts afresh.</summary>
    public void DraftNotMade(string error, DateTimeOffset now)
    {
        DraftBy = null;
        DraftStartedAt = null;
        DraftLeaseUntil = null;
        DraftKeyed = false;
        DraftError = Cut(error);
        Touch(now);
    }

    /// <summary>
    /// The outcome is unknown (or an earlier one still is). With <paramref name="release"/> nothing was sent this time, so
    /// the next request need not wait for the lease.
    /// </summary>
    public void DraftUnknown(string error, bool release, DateTimeOffset now)
    {
        if (release) DraftLeaseUntil = null;
        DraftError = Cut(error);
        Touch(now);
    }

    /// <summary>Content made the draft. An approved project is now ready for its workflow.</summary>
    public void AttachDraft(int postId, string publicId, DateTimeOffset now)
    {
        if (PostId is not null) throw new DomainException("The project already has its draft post.");
        if (postId <= 0 || string.IsNullOrWhiteSpace(publicId) || publicId.Length > PostPublicIdMaxLength)
            throw new DomainException("A draft post has an id and a public id.");
        PostId = postId;
        PostKey = KeyOfPost(TenantId, postId);
        PostPublicId = publicId;
        DraftBy = null;
        DraftStartedAt = null;
        DraftLeaseUntil = null;
        DraftKeyed = false;
        DraftError = null;
        Touch(now);
        // A project killed while the request ran keeps the post's id, and starts no workflow.
        if (State == ProjectState.Approved) Raise(new ProjectWasReady(Snapshot(), false));
    }

    /// <summary>
    /// The workflow reports where the project is. <paramref name="approvalNumber"/> is the approval it works on, so a late
    /// call about an earlier one changes nothing. False: the project is already there.
    /// </summary>
    public bool Report(ProjectState state, int approvalNumber, string? reason, string by, DateTimeOffset now)
    {
        if (state is ProjectState.Approved or ProjectState.Killed)
            throw new DomainException($"{state} is a moderator's decision, not a workflow report.");
        if (approvalNumber != ApprovalNumber)
            throw new DomainException($"This is about approval {approvalNumber}, but the project is at approval {ApprovalNumber}; read it again.");
        if (State == state) return false;
        if (!CanReport(State, state)) throw new DomainException($"A project that is {State} cannot become {state}.");
        if (PostId is null && state != ProjectState.NeedsModeration)
            throw new DomainException($"The project has no draft post yet, so it cannot become {state}.");
        var text = Text(reason);
        if (state == ProjectState.NeedsModeration && text is null)
            throw new DomainException("Returning a project to the moderator needs a reason.");
        Move(state, by, text, now);
        return true;
    }

    private static bool CanReport(ProjectState from, ProjectState to) => from switch
    {
        ProjectState.Approved => to is ProjectState.InProduction or ProjectState.NeedsModeration,
        ProjectState.InProduction => to is ProjectState.ReadyForDesk or ProjectState.NeedsModeration,
        ProjectState.ReadyForDesk => to is ProjectState.InProduction or ProjectState.Scheduled or ProjectState.Published
            or ProjectState.NeedsModeration,
        ProjectState.Scheduled => to is ProjectState.Published or ProjectState.NeedsModeration,
        _ => false
    };

    /// <summary>
    /// A moderator may correct a project that waits for them (NeedsModeration), or one that has no draft post yet.
    /// </summary>
    public void CheckCanFix(string? postKind)
    {
        if (State != ProjectState.NeedsModeration && !(State == ProjectState.Approved && PostId is null))
            throw new DomainException(
                $"A moderator corrects a project in NeedsModeration, or one without its draft post; this one is {State}.");
        if (DraftPending)
            throw new DomainException("The request for the draft post has no known outcome yet: retry the draft first.");
        if (postKind is not null && postKind != PostKind && PostId is not null)
            throw new DomainException("The kind cannot change once the draft post exists.");
    }

    /// <summary>
    /// The moderator's correction. From NeedsModeration it is a new approval (the workflow checks again); a project without
    /// its draft just keeps the corrected values.
    /// </summary>
    /// <param name="route">
    /// For a project with a press: its press after the correction and the workflow it then has. The workflow can differ
    /// from the stored one only when the kind or the press changes (before the draft), or when none was chosen.
    /// </param>
    public void Fix(string postKind, Guid sectionId, string sectionPath, IReadOnlyList<string> categories, string by, string? note,
        DateTimeOffset now, ProjectRoute? route = null)
    {
        CheckCanFix(postKind);
        if (PressId is not null && route is not null) Reroute(postKind.Trim(), route);
        var previousSection = SectionId;
        SetKind(postKind);
        SetSection(sectionId, sectionPath);
        SetCategories(categories);
        DraftError = null;

        if (State == ProjectState.NeedsModeration)
        {
            ApprovalNumber++;
            ApprovedBy = by;
            ApprovedAt = now;
            ApprovalNote = Text(note);
            Move(ProjectState.Approved, by, ApprovalNote, now);
            // Without a draft there is no workflow yet: attaching the draft announces it.
            if (PostId is not null) Raise(new ProjectWasReady(Snapshot(), true));
            // The schedule outlived the correction: the project must not stay open for work (ContentDesigner publishes then).
            if (PostScheduled) Move(ProjectState.Scheduled, by, null, now);
        }
        else
        {
            Touch(now);
            Raise(new ProjectDetailsWereChanged(Snapshot(), now));
        }

        if (previousSection != SectionId) Raise(new ProjectWasAssigned(Snapshot(), previousSection));
    }

    private void Reroute(string postKind, ProjectRoute route)
    {
        var moved = postKind != PostKind || route.PressId != PressId;
        if (moved && PostId is not null)
            throw new DomainException("The kind and the press cannot change once the draft post exists.");
        if (!moved && WorkflowDefinitionId is not null)
        {
            if (route.Workflow is { } other && other.OptionId != WorkflowId)
                throw new DomainException("The project already has its workflow, which cannot be changed.");
            return; // keeps the copy it has, whatever the listed entry says now
        }
        SetPress(route.PressId);
        SetWorkflow(route.Workflow);
    }

    private void SetPress(string pressId)
    {
        var press = pressId?.Trim() ?? "";
        if (press.Length is 0 or > PostWorkflow.PressIdMaxLength) throw new DomainException("A post has a press.");
        PressId = press;
    }

    private void SetWorkflow(ChosenWorkflow? workflow)
    {
        WorkflowId = workflow?.OptionId;
        WorkflowDefinitionId = workflow?.DefinitionId;
        WorkflowDefinitionVersion = workflow?.DefinitionVersion;
        WorkflowName = workflow?.Name;
        WorkflowNameAr = workflow?.NameAr;
        WorkflowIsSystem = workflow?.IsSystem ?? false;
    }

    /// <summary>The value of <see cref="PostKey"/>.</summary>
    public const int PostKeyMaxLength = 64 + 1 + 11;

    public static string KeyOfPost(string tenantId, int postId) =>
        $"{tenantId}/{postId.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>A moderator stops it for good, any time before it is published.</summary>
    public void Kill(string by, string? reason, DateTimeOffset now)
    {
        if (IsFinal) throw new DomainException($"A project can be killed before it is published; this one is {State}.");
        var text = Text(reason) ?? throw new DomainException("Killing a project needs a reason.");
        Move(ProjectState.Killed, by, text, now);
    }

    /// <summary>
    /// Content says the post changed its state (<c>content.post-state-changed.v1</c>). Content owns the post, so this is
    /// followed wherever it was done. A project is Scheduled for as long as its post is, also one still Approved: its
    /// workflow may not have started, or not reported yet. When the schedule is taken back, the project goes to the desk
    /// (ReadyForDesk), or back InProduction with a returned post, also after the live version was taken down
    /// (<see cref="ReflectUnpublished"/>). Events arrive in any order; only a newer one counts.
    /// Returns true when the project moved.
    /// </summary>
    public bool ReflectPostState(string? postState, int postVersion, string by, DateTimeOffset now)
    {
        if (postVersion <= ContentStateVersion) return false;
        ContentStateVersion = postVersion;
        var wasScheduled = PostScheduled;
        PostScheduled = postState == "Scheduled";
        ProjectState? next = postState switch
        {
            "Published" when !IsFinal => ProjectState.Published,
            "Scheduled" when State is ProjectState.Approved or ProjectState.InProduction or ProjectState.ReadyForDesk =>
                ProjectState.Scheduled,
            "Returned" or "Draft" when State is ProjectState.Scheduled or ProjectState.ReadyForDesk => ProjectState.InProduction,
            "Approved" or "AwaitingDeskReapproval" or "Submitted" or "Accepted" or "InReview" when State == ProjectState.Scheduled =>
                ProjectState.ReadyForDesk,
            _ => null
        };
        if (next is not { } state)
        {
            // A decision being made from the earlier value must not be saved over this one.
            if (wasScheduled != PostScheduled) Touch(now);
            return false;
        }
        Move(state, by, null, now);
        return true;
    }

    /// <summary>
    /// Content says the post's live version was taken down or unpublished (<c>content.post-unpublished.v1</c>): readers
    /// get nothing until the desk publishes it again, so a Published project goes back to the desk (ReadyForDesk). An
    /// edit of a published post does not come here: its live version stays, and so does the project. The same save may
    /// also send the post's new state, with the same version and in either order, so an event as new as the last one
    /// counts. Returns true when the project moved.
    /// </summary>
    public bool ReflectUnpublished(int postVersion, string by, DateTimeOffset now)
    {
        if (postVersion < ContentStateVersion) return false;
        ContentStateVersion = postVersion;
        var wasScheduled = PostScheduled;
        PostScheduled = false;
        // Scheduled: the take down overtook the news of the publication, or cancelled a planned republication.
        if (State is not (ProjectState.Published or ProjectState.Scheduled))
        {
            // A decision being made from the earlier value must not be saved over this one.
            if (wasScheduled) Touch(now);
            return false;
        }
        Move(ProjectState.ReadyForDesk, by, null, now);
        return true;
    }

    /// <summary>
    /// Content says the post's categories changed: the project keeps them. Whether the Section still serves them is the
    /// workflow's check. Returns true when they differ.
    /// </summary>
    public bool ReflectCategories(IReadOnlyList<string> categories, int postVersion, DateTimeOffset now)
    {
        if (postVersion <= ContentCategoriesVersion) return false;
        ContentCategoriesVersion = postVersion;
        if (IsFinal || categories.Count == 0 || categories.SequenceEqual(Categories, StringComparer.Ordinal)) return false;
        SetCategories(categories);
        Touch(now);
        Raise(new ProjectDetailsWereChanged(Snapshot(), now));
        return true;
    }

    /// <summary>Organization moved a unit: the stored paths at or below it follow. Not a change of the project.</summary>
    public bool RebaseUnit(string oldPath, string newPath)
    {
        var section = Rebased(SectionPath, oldPath, newPath);
        var proposal = Rebased(ProposalUnitPath, oldPath, newPath);
        var changed = section != SectionPath || proposal != ProposalUnitPath;
        SectionPath = section;
        ProposalUnitPath = proposal;
        return changed;
    }

    private static string Rebased(string path, string oldPath, string newPath) =>
        path == oldPath || path.StartsWith(oldPath + "/", StringComparison.Ordinal) ? newPath + path[oldPath.Length..] : path;

    public ProjectSnapshot Snapshot() =>
        new(Id, ProposalId, Version, ApprovalNumber, State, PostId, PostPublicId, PostKind, SectionId, SectionPath, Categories, Title,
            ProposalAuthorId, ProposalUnitId, ProposalUnitPath, ApprovedBy, ApprovedAt, ApprovalNote);

    private void Move(ProjectState state, string by, string? reason, DateTimeOffset now)
    {
        var previous = State;
        State = state;
        StateReason = reason;
        Touch(now);
        Raise(new ProjectStateWasChanged(Snapshot(), previous, by, reason, now));
    }

    private void SetKind(string postKind)
    {
        var kind = postKind?.Trim() ?? "";
        if (kind.Length is 0 or > PostKindMaxLength) throw new DomainException("A project has a post kind.");
        PostKind = kind;
    }

    private void SetSection(Guid sectionId, string sectionPath)
    {
        if (sectionId == Guid.Empty || string.IsNullOrWhiteSpace(sectionPath) || sectionPath.Length > Proposal.UnitPathMaxLength)
            throw new DomainException("A project has a Section.");
        SectionId = sectionId;
        SectionPath = sectionPath;
    }

    private void SetCategories(IReadOnlyList<string> categories)
    {
        var list = categories.Select(c => c?.Trim() ?? "").Distinct(StringComparer.Ordinal).ToList();
        if (list.Count is 0 or > Proposal.MaxCategories
            || list.Any(c => c.Length is 0 or > Proposal.CategoryIdMaxLength || c.Any(char.IsControl)))
            throw new DomainException($"A post is in 1 to {Proposal.MaxCategories} categories.");
        CategoryList = string.Join('\n', list);
    }

    private static string? Text(string? text)
    {
        var value = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return value?.Length > ReasonMaxLength ? throw new DomainException($"A note or reason is at most {ReasonMaxLength} characters.") : value;
    }

    private static string Cut(string text) => text.Length <= ErrorMaxLength ? text : text[..ErrorMaxLength];

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }
}
