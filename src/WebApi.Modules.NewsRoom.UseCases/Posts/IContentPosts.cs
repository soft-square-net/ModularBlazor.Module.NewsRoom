using System.Text.Json;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

/// <summary>A Content category: its press matters, since a post's categories are all of one press.</summary>
public sealed record ContentCategory(string Id, string PressId);

/// <summary>A Content post as NewsRoom needs it.</summary>
/// <param name="Categories">The primary category first.</param>
/// <param name="PressId">The project's press, when it has one: a category is a Taxonomies term, which can be a category of several presses.</param>
public sealed record ContentPost(int Id, string PublicId, string PostKind, string Title, string OwnerId, string State, int Version,
    DateTimeOffset CreatedAt, IReadOnlyList<string> Categories);

/// <summary>The draft post to make: a root of its kind with the proposal's values.</summary>
/// <param name="Body">Content's plain body text, for a kind whose root has no <c>body</c> value.</param>
/// <param name="Content">The root's values, a JSON object.</param>
/// <param name="Categories">The primary category first.</param>
/// <param name="PressId">The project's press, when it has one: a category is a Taxonomies term, which can be a category of several presses.</param>
public sealed record NewDraft(string PostKind, int KindVersion, string Title, string Body, JsonElement Content,
    IReadOnlyList<string> Categories, string? PressId = null);

/// <summary>
/// Content's posts, over its API (implemented in Infrastructure, as the caller).
/// Every method throws <see cref="ContentRefusedException"/> when Content certainly did nothing, and
/// <see cref="ContentUnavailableException"/> when it could not be reached or the outcome is unknown.
/// </summary>
public interface IContentPosts
{
    Task<IReadOnlyList<ContentCategory>> CategoriesAsync(CancellationToken ct);

    /// <summary>
    /// How many minutes a task of this press and Section gets, as Content resolves it: the Section's time on the press,
    /// else the press's, else the system default. The caller needs a post or review permission of Content.
    /// </summary>
    Task<int> ProcessingMinutesAsync(string pressId, Guid sectionId, CancellationToken ct);

    /// <summary>
    /// Makes a draft owned by the caller. A repeat with the same <paramref name="idempotencyKey"/> (at most 200 characters,
    /// unique in the tenant) by the same caller answers with the post made first, whatever else the request says; another
    /// caller's repeat is refused (409).
    /// </summary>
    Task<ContentPost> CreateAsync(NewDraft draft, string idempotencyKey, CancellationToken ct);

    /// <summary>One post; null when it does not exist or the caller may not see it.</summary>
    Task<ContentPost?> FindAsync(int postId, CancellationToken ct);

    /// <summary>
    /// The ids of the caller's own drafts of this kind, primary category and title. Only for a request made before requests
    /// had an idempotency key.
    /// </summary>
    Task<IReadOnlyList<int>> MyDraftsAsync(string postKind, string primaryCategoryId, string title, CancellationToken ct);

    /// <summary>Sets a post's categories, the primary one first.</summary>
    Task SetCategoriesAsync(int postId, int version, IReadOnlyList<string> categories, CancellationToken ct);
}

/// <summary>Content answered no: nothing was made or changed.</summary>
public sealed class ContentRefusedException(int status, string message) : Exception(message)
{
    /// <summary>Content's HTTP status.</summary>
    public int Status { get; } = status;
}

/// <summary>Content could not be reached or did not answer properly; whether it did what was asked is unknown.</summary>
public sealed class ContentUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
