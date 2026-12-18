namespace soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;

/// <summary>
/// A workflow a moderator may choose for the posts of one kind, or of any kind (<see cref="AnyKind"/>): for every press (<see cref="SystemPress"/>) or for one
/// press. It names one exact version of a definition, which the workflow service starts; NewsRoom stores the definition's
/// id as text, as the engine is another module and checks the definition's press itself when it starts it.
/// <para>An entry converted from a unit binding waits for a check (<see cref="NeedsReview"/>): nothing can choose it
/// until someone who manages its scope saves it.</para>
/// </summary>
public sealed class PostWorkflow : AggregateRoot<int>, ITenantOwned
{
    /// <summary>The scope of the entries that are for every press; the engine's label for such a definition.</summary>
    public const string SystemPress = "system";

    /// <summary>The post kind of the entries that serve any type: the fallback after the post's own kind.</summary>
    public const string AnyKind = "*";

    public const int PostKindMaxLength = 100;
    public const int PressIdMaxLength = 100;
    public const int DefinitionIdMaxLength = 200;
    public const int NameMaxLength = 200;
    public const int UserIdMaxLength = 200;

    /// <summary>Tenant id, post kind, press id and two separators.</summary>
    public const int DefaultKeyMaxLength = 64 + PostKindMaxLength + PressIdMaxLength + 2;

    private PostWorkflow() { } // EF Core

    public string TenantId { get; set; } = "";

    /// <summary>A DynamicFields root post field key, such as <c>post.news</c>, or <see cref="AnyKind"/>.</summary>
    public string PostKind { get; private set; } = "";

    /// <summary>A Content press id, or <see cref="SystemPress"/>.</summary>
    public string PressId { get; private set; } = SystemPress;

    public string DefinitionId { get; private set; } = "";

    /// <summary>The exact version that runs. Null only on a converted entry that still waits for its check.</summary>
    public int? DefinitionVersion { get; private set; }

    public string Name { get; private set; } = "";
    public string? NameAr { get; private set; }

    /// <summary>
    /// Set on the one default of its kind and scope (null on every other entry): unique, so there are never two, whatever
    /// two requests do at once.
    /// </summary>
    public string? DefaultKey { get; private set; }

    public bool NeedsReview { get; private set; }

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Bumped by every change; a concurrency token.</summary>
    public int Version { get; private set; }

    public bool IsSystem => PressId == SystemPress;

    public bool IsDefault => DefaultKey is not null;

    /// <summary>Whether a moderator may choose it.</summary>
    public bool Choosable => !NeedsReview && DefinitionVersion is not null;

    /// <summary>Whether a post of this kind and press may run it.</summary>
    public bool Serves(string postKind, string pressId) =>
        (PostKind == AnyKind || string.Equals(PostKind, postKind, StringComparison.Ordinal))
        && (IsSystem || string.Equals(PressId, pressId, StringComparison.Ordinal));

    /// <param name="pressId">Null or <see cref="SystemPress"/>: for every press.</param>
    public static PostWorkflow Create(string postKind, string? pressId, string definitionId, int? definitionVersion, string name,
        string? nameAr, string by, DateTimeOffset now)
    {
        var kind = postKind?.Trim() ?? "";
        if (kind.Length is 0 or > PostKindMaxLength)
            throw new DomainException($"A workflow is listed for a post kind of at most {PostKindMaxLength} characters.");
        var press = string.IsNullOrWhiteSpace(pressId) ? SystemPress : pressId.Trim();
        if (press.Length > PressIdMaxLength || press.Contains('/') || press.Contains(':') || press.Any(char.IsControl))
            throw new DomainException("A workflow is listed for every press or for one press.");
        var workflow = new PostWorkflow { PostKind = kind, PressId = press, CreatedAt = now };
        workflow.Set(definitionId, definitionVersion, name, nameAr, by, now);
        return workflow;
    }

    /// <summary>
    /// Changes what runs and what it is called; the kind and the scope never change. Saving it is the check a converted
    /// entry waits for. Projects keep their own copy, so no project changes.
    /// </summary>
    public void Set(string definitionId, int? definitionVersion, string name, string? nameAr, string by, DateTimeOffset now)
    {
        var id = definitionId?.Trim() ?? "";
        if (id.Length is 0 or > DefinitionIdMaxLength)
            throw new DomainException($"Name a workflow definition of at most {DefinitionIdMaxLength} characters.");
        if (definitionVersion is not >= 1)
            throw new DomainException("Give the exact version of the definition that is to run: a published version, 1 or more.");
        var english = name?.Trim() ?? "";
        if (english.Length is 0 or > NameMaxLength) throw new DomainException($"A workflow has a name of at most {NameMaxLength} characters.");
        var arabic = string.IsNullOrWhiteSpace(nameAr) ? null : nameAr.Trim();
        if (arabic?.Length > NameMaxLength) throw new DomainException($"A name is at most {NameMaxLength} characters.");

        DefinitionId = id;
        DefinitionVersion = definitionVersion;
        Name = english;
        NameAr = arabic;
        NeedsReview = false;
        Touch(by, now);
    }

    /// <summary>Preselected for its kind and scope. The caller takes the mark off the entry that had it, in the same save.</summary>
    public void MakeDefault(string tenantId, string by, DateTimeOffset now)
    {
        if (!Choosable) throw new DomainException("Only a workflow that can be chosen can be the default.");
        var key = $"{tenantId}/{PostKind}/{PressId}";
        if (DefaultKey == key) return;
        DefaultKey = key;
        Touch(by, now);
    }

    public void ClearDefault(string by, DateTimeOffset now)
    {
        if (DefaultKey is null) return;
        DefaultKey = null;
        Touch(by, now);
    }

    /// <summary>
    /// The preselected workflow of a post: among <paramref name="candidates"/>, the default of its kind (the press's own,
    /// else the system's), else the default for any type (the press's own, else the system's).
    /// </summary>
    public static PostWorkflow? DefaultFor(IEnumerable<PostWorkflow> candidates, string postKind, string pressId)
    {
        var defaults = candidates.Where(w => w.IsDefault && w.Choosable && w.Serves(postKind, pressId)).ToList();
        return defaults.OrderBy(w => w.PostKind == AnyKind).ThenBy(w => w.IsSystem).FirstOrDefault();
    }

    private void Touch(string by, DateTimeOffset now)
    {
        UpdatedBy = by;
        UpdatedAt = now;
        Version++;
    }
}
