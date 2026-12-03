using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Http.FakeGateway;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Http;

/// <summary>
/// The calls that make draft posts. What matters most: which failures mean "nothing was made" (refused) and which leave
/// the outcome unknown (unavailable).
/// </summary>
public class ContentClientTests
{
    private const string Post = """
        { "id": 7, "publicId": "pub-7", "postKind": "post.news", "title": "A story", "ownerId": "moderator", "state": "Draft",
          "version": 2, "createdAt": "2026-11-28T09:00:00Z", "categoryId": "politics", "categories": ["economy", "politics"] }
        """;

    private const string Key = "newsroom:project:0:1:abc";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IOptions<NewsRoomOptions> Settings(string url) => Options.Create(new NewsRoomOptions { ApiBaseUrl = url });

    private static ContentPostsApi Content(FakeGateway gateway, string url = "http://gateway") =>
        new(new HttpClient(gateway), Caller(), Substitute.For<ITenantContext>(), Settings(url));

    private static NewDraft Draft() =>
        new("post.news", 3, "A story", "Words", JsonDocument.Parse("""{ "headline": "A story" }""").RootElement.Clone(),
            ["politics", "economy"]);

    [Fact]
    public async Task ADraftIsCreatedAsTheCallerWithoutAUnit()
    {
        var gateway = new FakeGateway(_ => Json(Post, HttpStatusCode.Created));

        var post = await Content(gateway).CreateAsync(Draft(), Key, Ct);

        post.Id.ShouldBe(7);
        post.PublicId.ShouldBe("pub-7");
        post.Categories.ShouldBe(["politics", "economy"]); // the primary one first
        var request = gateway.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Path.ShouldBe(ContentPostsApi.PostsPath);
        request.Authorization.ShouldBe("Bearer caller-token");
        request.Tenant.ShouldBe("acme");
        var body = JsonDocument.Parse(request.Body!).RootElement;
        body.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["categoryId", "title", "body", "postKind", "document", "categoryIds", "idempotencyKey"], ignoreOrder: true);
        body.GetProperty("idempotencyKey").GetString().ShouldBe(Key);
        body.GetProperty("categoryId").GetString().ShouldBe("politics");
        var document = body.GetProperty("document");
        document.GetProperty("schemaId").GetString().ShouldBe("post.news");
        document.GetProperty("schemaVersion").GetInt32().ShouldBe(3);
        document.GetProperty("content").GetProperty("headline").GetString().ShouldBe("A story");
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(409)]
    [InlineData(422)]
    public async Task A4xxMeansNothingWasMade(int status)
    {
        var gateway = new FakeGateway(_ => Json("""{ "detail": "Because." }""", (HttpStatusCode)status, "application/problem+json"));

        var refused = await Should.ThrowAsync<ContentRefusedException>(() => Content(gateway).CreateAsync(Draft(), Key, Ct));

        refused.Status.ShouldBe(status);
        refused.Message.ShouldBe("Because.");
    }

    [Theory]
    [InlineData(408, "")]
    [InlineData(500, "")]
    [InlineData(502, "")]
    [InlineData(503, "")]
    [InlineData(201, "not json")]
    [InlineData(201, "{}")]
    [InlineData(201, "null")]
    public async Task AnythingElseLeavesTheOutcomeUnknown(int status, string answer)
    {
        var gateway = new FakeGateway(_ => Json(answer, (HttpStatusCode)status));

        await Should.ThrowAsync<ContentUnavailableException>(() => Content(gateway).CreateAsync(Draft(), Key, Ct));
    }

    [Fact]
    public async Task ABrokenConnectionLeavesTheOutcomeUnknown()
    {
        var gateway = new FakeGateway(_ => throw new HttpRequestException("reset"));

        await Should.ThrowAsync<ContentUnavailableException>(() => Content(gateway).CreateAsync(Draft(), Key, Ct));
    }

    [Fact]
    public async Task WithoutAGatewayNothingIsSent()
    {
        var gateway = new FakeGateway(_ => Json(Post));

        (await Should.ThrowAsync<ContentRefusedException>(() => Content(gateway, "").CreateAsync(Draft(), Key, Ct))).Status.ShouldBe(503);

        gateway.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task AMissingPostIsNull() =>
        (await Content(new FakeGateway(_ => Json("{}", HttpStatusCode.NotFound))).FindAsync(7, Ct)).ShouldBeNull();

    [Fact]
    public async Task OnlyMatchingDraftsOfTheCallerAreCandidates()
    {
        const string mine = """
            [ { "id": 1, "postKind": "post.news", "categoryId": "politics", "title": "A story", "state": "Draft" },
              { "id": 2, "postKind": "post.video", "categoryId": "politics", "title": "A story", "state": "Draft" },
              { "id": 3, "postKind": "post.news", "categoryId": "sport", "title": "A story", "state": "Draft" },
              { "id": 4, "postKind": "post.news", "categoryId": "politics", "title": "Another", "state": "Draft" },
              { "id": 5, "postKind": "post.news", "categoryId": "politics", "title": "A story", "state": "Published" } ]
            """;
        var gateway = new FakeGateway(request =>
        {
            request.RequestUri!.Query.ShouldBe("?view=Mine");
            return Json(mine);
        });

        (await Content(gateway).MyDraftsAsync("post.news", "politics", "A story", Ct)).ShouldBe([1]);
    }

    [Fact]
    public async Task CategoriesComeWithTheirTerms()
    {
        var gateway = new FakeGateway(_ => Json("""
            [ { "id": "daily-42", "pressId": "daily", "name": "Sports", "termId": 42 },
              { "id": "politics", "pressId": "daily", "name": "Politics", "termId": null } ]
            """));

        (await Content(gateway).CategoriesAsync(Ct)).ShouldBe([new("daily-42", "daily", 42), new("politics", "daily")]);
    }

    [Fact]
    public async Task CategoriesAreSetWithThePostsVersion()
    {
        var gateway = new FakeGateway(_ => Json(Post));

        await Content(gateway).SetCategoriesAsync(7, 2, ["sport", "economy"], Ct);

        var request = gateway.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Put);
        request.Path.ShouldBe($"{ContentPostsApi.PostsPath}/7/categories");
        var body = JsonDocument.Parse(request.Body!).RootElement;
        body.GetProperty("version").GetInt32().ShouldBe(2);
        body.GetProperty("primaryCategoryId").GetString().ShouldBe("sport");
    }

    [Fact]
    public async Task PostKindsAndTheirSingleValuesComeFromDynamicFields()
    {
        var gateway = new FakeGateway(request => request.RequestUri!.AbsolutePath == DynamicFieldsPostKinds.KindsPath
            ? Json("""[ { "key": "post.news", "version": 3, "urlPrefix": "news" } ]""")
            : Json("""
                { "field": { "key": "post.news", "properties": [
                    { "key": "headline", "kind": "Text", "multiple": false },
                    { "key": "image", "kind": "Asset", "multiple": true } ] } }
                """));
        var kinds = new DynamicFieldsPostKinds(new HttpClient(gateway), Caller(), Substitute.For<ITenantContext>(),
            Settings("http://gateway"));

        (await kinds.ListAsync(Ct)).ShouldBe([new PostKindInfo("post.news", 3)]);
        (await kinds.ValuesAsync("post.news", 3, Ct)).ShouldHaveSingleItem().Key.ShouldBe("headline");

        gateway.Requests[1].Path.ShouldBe("/api/dynamicfields/fields/post.news/versions/3");
        gateway.Requests.ShouldAllBe(r => r.Authorization == "Bearer caller-token" && r.Tenant == "acme");
    }

    [Theory]
    [InlineData(403, "")]
    [InlineData(500, "")]
    [InlineData(200, "not json")]
    [InlineData(200, "{}")]
    public async Task ADynamicFieldsFailureIsUnavailable(int status, string answer)
    {
        var kinds = new DynamicFieldsPostKinds(new HttpClient(new FakeGateway(_ => Json(answer, (HttpStatusCode)status))), Caller(),
            Substitute.For<ITenantContext>(), Settings("http://gateway"));

        await Should.ThrowAsync<PostKindsUnavailableException>(() => kinds.ValuesAsync("post.news", 3, Ct));
    }
}
