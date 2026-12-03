using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;

/// <summary>
/// <see cref="IContentPosts"/> over Content's API, through the gateway, as the caller: a moderator, who needs
/// <c>content.author</c> in the categories. NewsRoom never sets a post's unit (the workflow does).
/// <para>An answer of 4xx (but 408) means Content did nothing; anything else that is not a success leaves the outcome
/// unknown.</para>
/// </summary>
public sealed class ContentPostsApi(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant,
    IOptions<NewsRoomOptions> options) : IContentPosts
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public const string CategoriesPath = "/api/content/categories";
    public const string PostsPath = "/api/content/posts";
    public const string ProcessingTimePath = "/api/content/processing-times/resolve";

    private sealed record ProcessingTimeWire(int Minutes);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record CategoryWire(string? Id, string? PressId);

    private sealed record SummaryWire(int Id, string? PostKind, string? CategoryId, string? Title, string? State);

    private sealed record PostWire(int Id, string? PublicId, string? PostKind, string? Title, string? OwnerId, string? State, int Version,
        DateTimeOffset CreatedAt, string? CategoryId, List<string>? Categories);

    private sealed record ProblemWire(string? Title, string? Detail);

    public async Task<IReadOnlyList<ContentCategory>> CategoriesAsync(CancellationToken ct)
    {
        var found = await SendAsync<List<CategoryWire>>(HttpMethod.Get, CategoriesPath, null, ct);
        return [.. found.Where(c => c is { Id.Length: > 0, PressId: not null }).Select(c => new ContentCategory(c.Id!, c.PressId!))];
    }

    public async Task<int> ProcessingMinutesAsync(string pressId, Guid sectionId, CancellationToken ct) =>
        (await SendAsync<ProcessingTimeWire>(HttpMethod.Get,
            $"{ProcessingTimePath}?pressId={Uri.EscapeDataString(pressId)}&unitId={sectionId}", null, ct)).Minutes;

    public async Task<ContentPost> CreateAsync(NewDraft draft, string idempotencyKey, CancellationToken ct)
    {
        var body = new
        {
            categoryId = draft.Categories[0],
            title = draft.Title,
            body = draft.Body,
            postKind = draft.PostKind,
            document = new
            {
                schemaId = draft.PostKind,
                schemaVersion = draft.KindVersion,
                content = draft.Content,
                style = new { },
                children = Array.Empty<object>()
            },
            categoryIds = draft.Categories,
            // Content's categories are Taxonomies terms, and one term can be a category of several presses: the
            // project's press says which (Content refuses such an id without it).
            pressId = draft.PressId,
            idempotencyKey
        };
        return Post(await SendAsync<PostWire>(HttpMethod.Post, PostsPath, body, ct));
    }

    public async Task<ContentPost?> FindAsync(int postId, CancellationToken ct)
    {
        try
        {
            return Post(await SendAsync<PostWire>(HttpMethod.Get, $"{PostsPath}/{postId}", null, ct));
        }
        catch (ContentRefusedException e) when (e.Status == (int)HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<int>> MyDraftsAsync(string postKind, string primaryCategoryId, string title, CancellationToken ct)
    {
        var mine = await SendAsync<List<SummaryWire>>(HttpMethod.Get, PostsPath + "?view=Mine", null, ct);
        return
        [
            .. mine.Where(p => p.Id > 0 && p.PostKind == postKind && p.CategoryId == primaryCategoryId && p.Title == title
                               && p.State == "Draft").Select(p => p.Id)
        ];
    }

    public async Task SetCategoriesAsync(int postId, int version, IReadOnlyList<string> categories, CancellationToken ct) =>
        await SendAsync<PostWire>(HttpMethod.Put, $"{PostsPath}/{postId}/categories",
            new { version, primaryCategoryId = categories[0], categoryIds = categories }, ct);

    private static ContentPost Post(PostWire p)
    {
        if (p.Id <= 0 || p.PublicId is not { Length: > 0 } publicId)
            throw new ContentUnavailableException("Content's answer is not a post");
        var primary = p.CategoryId ?? p.Categories?.FirstOrDefault() ?? "";
        List<string> categories = [primary, .. (p.Categories ?? []).Where(c => c != primary)];
        return new ContentPost(p.Id, publicId, p.PostKind ?? "", p.Title ?? "", p.OwnerId ?? "", p.State ?? "", p.Version, p.CreatedAt,
            categories);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct) where T : class
    {
        var baseUrl = CallerRequest.Gateway(options.Value.ApiBaseUrl)
                      // Nothing was sent, so nothing was made.
                      ?? throw new ContentRefusedException(503, "NewsRoom:ApiBaseUrl is not set to an http(s) address");
        try
        {
            using var request = new HttpRequestMessage(method, baseUrl + path);
            if (body is not null) request.Content = JsonContent.Create(body, options: Json);
            request.Headers.CopyCaller(accessor, tenant);
            using var response = await http.SendAsync(request, ct);

            var status = (int)response.StatusCode;
            if (status is >= 400 and < 500 && response.StatusCode != HttpStatusCode.RequestTimeout)
                throw new ContentRefusedException(status, await ReasonAsync(response, ct));
            if (!response.IsSuccessStatusCode)
                throw new ContentUnavailableException($"Content answered {status} {response.ReasonPhrase}");
            return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                   ?? throw new ContentUnavailableException("Content sent an empty answer");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new ContentUnavailableException($"Content could not be reached: {e.Message}", e);
        }
    }

    private static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            if (response.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json"
                && await response.Content.ReadFromJsonAsync<ProblemWire>(Json, ct) is { } problem
                && (problem.Detail ?? problem.Title) is { Length: > 0 } reason)
                return reason;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or HttpRequestException)
        {
            // The status says enough.
        }
        return response.ReasonPhrase ?? "refused";
    }
}
