using System.Text.Json;

namespace soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

/// <summary>
/// A member's story idea, filed under an Organization unit. Its form is the DynamicFields field <c>proposal.default</c>,
/// which a tenant may extend, so the values are kept as the JSON object the form produced; NewsRoom itself only reads
/// the <c>title</c>. The suggested categories (Content category ids) are NewsRoom's own, next to the form.
/// <para>The aggregate keeps the state machine and the author rule. Who may moderate (a permission on the unit's scopes)
/// is checked by the use cases, and whether the values match the form is checked by DynamicFields before
/// <see cref="Submit"/>.</para>
/// </summary>
public sealed class Proposal : AggregateRoot<int>, ITenantOwned
{
    /// <summary>The key of the DynamicFields field that is the proposal's form.</summary>
    public const string FormKey = "proposal.default";

    /// <summary>The one value of the form NewsRoom relies on.</summary>
    public const string TitleKey = "title";

    public const int TitleMaxLength = 300;
    public const int ValuesMaxLength = 256 * 1024;
    public const int MaxCategories = 20;
    public const int CategoryIdMaxLength = 64;
    public const int NoteMaxLength = 1000;
    public const int UnitPathMaxLength = 1000;

    /// <summary>The longest <see cref="CategoryList"/>: every category at its longest, and the line breaks between them.</summary>
    public const int CategoryListMaxLength = MaxCategories * (CategoryIdMaxLength + 1);

    private Proposal() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the proposal is saved.</summary>
    public string TenantId { get; set; } = "";

    public string AuthorId { get; private set; } = "";

    /// <summary>The Organization unit the proposal belongs to: moderation is granted on it or above it.</summary>
    public Guid UnitId { get; private set; }

    /// <summary>The unit's path (<c>/{root}/.../{unit}</c>, 32-digit ids), kept up to date when the unit moves.</summary>
    public string UnitPath { get; private set; } = "";

    /// <summary>The form's <c>title</c> value, copied for lists; null while a draft has none (Oracle stores "" as null).</summary>
    public string? Title { get; private set; }

    /// <summary>The form's values: the JSON object, as the author sent it.</summary>
    public string ValuesJson { get; private set; } = "{}";

    /// <summary>The suggested categories, one per line (null: none). Read them through <see cref="SuggestedCategories"/>.</summary>
    public string? CategoryList { get; private set; }

    public IReadOnlyList<string> SuggestedCategories => CategoryList is null ? [] : CategoryList.Split('\n');

    public ProposalState State { get; private set; }

    /// <summary>The version of <c>proposal.default</c> the values were last validated against; null before the first submission.</summary>
    public int? FormVersion { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    public string? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>The note of the last decision; cleared when the proposal is submitted again.</summary>
    public string? DecisionNote { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Bumped by every change; a concurrency token, so a stale change fails instead of overwriting.</summary>
    public int Version { get; private set; }

    /// <summary>The author may change it (and submit it).</summary>
    public bool IsEditable => State is ProposalState.Draft or ProposalState.Returned;

    public static Proposal Create(string authorId, Guid unitId, string unitPath, JsonElement values,
        IReadOnlyList<string>? suggestedCategories, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(authorId)) throw new DomainException("A proposal needs its author.");
        var proposal = new Proposal { AuthorId = authorId, CreatedAt = now, UpdatedAt = now, Version = 1 };
        proposal.SetContent(unitId, unitPath, values, suggestedCategories);
        return proposal;
    }

    /// <summary>The author changes a draft or a returned proposal.</summary>
    public void Edit(string by, Guid unitId, string unitPath, JsonElement values, IReadOnlyList<string>? suggestedCategories, DateTimeOffset now)
    {
        RequireAuthor(by);
        RequireEditable("changed");
        SetContent(unitId, unitPath, values, suggestedCategories);
        Touch(now);
    }

    /// <summary>
    /// The author sends it to moderation. The caller has already had the values accepted by version
    /// <paramref name="formVersion"/> of <c>proposal.default</c>.
    /// </summary>
    public void Submit(string by, int formVersion, DateTimeOffset now)
    {
        RequireAuthor(by);
        RequireEditable("submitted");
        if (Title is null) throw new DomainException("A proposal needs a title before it is submitted.");
        if (formVersion < 1) throw new DomainException($"A submitted proposal names the published version of {FormKey} it matches.");

        var resubmitted = State == ProposalState.Returned;
        State = ProposalState.Submitted;
        FormVersion = formVersion;
        SubmittedAt = now;
        DecidedBy = null;
        DecidedAt = null;
        DecisionNote = null;
        Touch(now);
        Raise(new ProposalWasSubmitted(Id, Version, Title, AuthorId, UnitId, UnitPath, SuggestedCategories, formVersion, resubmitted, now));
    }

    /// <summary>A moderator sends it back to the author, saying why.</summary>
    public void Return(string by, string? note, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(note)) throw new DomainException("Returning a proposal needs a note that says what to change.");
        Decide(ProposalState.Returned, by, note, now);
    }

    /// <summary>A moderator refuses it for good.</summary>
    public void Cancel(string by, string? note, DateTimeOffset now) => Decide(ProposalState.Cancelled, by, note, now);

    /// <summary>
    /// A moderator approves it. Approval creates the post projects with it (PR N2), in the same unit of work; there is
    /// no endpoint for approving yet.
    /// </summary>
    public void Approve(string by, string? note, DateTimeOffset now) => Decide(ProposalState.Approved, by, note, now);

    /// <summary>Only a draft can be deleted: once submitted, a proposal is part of the newsroom's record.</summary>
    public void CheckCanDelete(string by)
    {
        RequireAuthor(by);
        if (State != ProposalState.Draft) throw new DomainException($"Only a draft can be deleted; this proposal is {State}.");
    }

    /// <summary>
    /// Organization moved a unit: a proposal at or below <paramref name="oldPath"/> follows it. Not an edit, so the version
    /// stays (the author's open form stays valid).
    /// </summary>
    public bool RebaseUnit(string oldPath, string newPath)
    {
        if (UnitPath != oldPath && !UnitPath.StartsWith(oldPath + "/", StringComparison.Ordinal)) return false;
        UnitPath = newPath + UnitPath[oldPath.Length..];
        return true;
    }

    private void Decide(ProposalState decision, string by, string? note, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException("A decision needs who made it.");
        if (State != ProposalState.Submitted) throw new DomainException($"Only a submitted proposal can be decided; this one is {State}.");
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text?.Length > NoteMaxLength) throw new DomainException($"A note is at most {NoteMaxLength} characters.");

        State = decision;
        DecidedBy = by;
        DecidedAt = now;
        DecisionNote = text;
        Touch(now);
        Raise(new ProposalWasDecided(Id, Version, decision, Title!, AuthorId, UnitId, UnitPath, SuggestedCategories, by, text, now));
    }

    private void SetContent(Guid unitId, string unitPath, JsonElement values, IReadOnlyList<string>? suggestedCategories)
    {
        if (unitId == Guid.Empty || string.IsNullOrWhiteSpace(unitPath)) throw new DomainException("A proposal belongs to a unit.");
        if (unitPath.Length > UnitPathMaxLength) throw new DomainException("The unit is too deep in the organization tree.");
        if (values.ValueKind != JsonValueKind.Object) throw new DomainException("A proposal's values are a JSON object.");
        var json = values.GetRawText();
        if (json.Length > ValuesMaxLength) throw new DomainException($"A proposal's values are at most {ValuesMaxLength / 1024} KB.");

        var categories = new List<string>();
        foreach (var id in suggestedCategories ?? [])
        {
            var category = id?.Trim() ?? "";
            if (category.Length is 0 or > CategoryIdMaxLength || category.Any(char.IsControl))
                throw new DomainException($"A suggested category is an id of 1 to {CategoryIdMaxLength} characters.");
            if (!categories.Contains(category, StringComparer.Ordinal)) categories.Add(category);
        }
        if (categories.Count > MaxCategories) throw new DomainException($"A proposal suggests at most {MaxCategories} categories.");

        var title = values.TryGetProperty(TitleKey, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";
        if (title.Length > TitleMaxLength) throw new DomainException($"A proposal's title is at most {TitleMaxLength} characters.");

        UnitId = unitId;
        UnitPath = unitPath;
        ValuesJson = json;
        Title = title.Length == 0 ? null : title;
        CategoryList = categories.Count == 0 ? null : string.Join('\n', categories);
    }

    private void RequireAuthor(string by)
    {
        if (!string.Equals(by, AuthorId, StringComparison.Ordinal)) throw new DomainException("Only the proposal's author can do this.");
    }

    private void RequireEditable(string what)
    {
        if (!IsEditable) throw new DomainException($"A proposal can be {what} while it is a draft or returned; this one is {State}.");
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }
}
