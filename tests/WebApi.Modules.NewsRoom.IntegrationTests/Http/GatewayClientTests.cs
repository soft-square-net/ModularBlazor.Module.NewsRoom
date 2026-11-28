using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Http.FakeGateway;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Http;

/// <summary>
/// The calls to DynamicFields and Organization. What matters most: only DynamicFields' own "valid" passes, and every
/// other answer is unavailable, never a pass.
/// </summary>
public class GatewayClientTests
{
    private const string Version = """{ "field": { "key": "proposal.default", "version": 5 }, "publishedAt": "2026-11-01T00:00:00Z" }""";
    private const string Passes = """{ "valid": true, "issues": [] }""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly JsonElement Values = JsonDocument.Parse("""{ "title": "A story" }""").RootElement.Clone();

    private static IOptions<NewsRoomOptions> Settings(string url = "http://gateway") => Options.Create(new NewsRoomOptions { ApiBaseUrl = url });

    private static DynamicFieldsProposalForm Form(FakeGateway gateway, string url = "http://gateway") =>
        new(new HttpClient(gateway), Caller(), Substitute.For<ITenantContext>(), Settings(url));

    private static FakeGateway DynamicFields(Func<HttpResponseMessage>? version = null, Func<HttpResponseMessage>? report = null) =>
        new(request => request.Method == HttpMethod.Get ? (version ?? (() => Json(Version)))() : (report ?? (() => Json(Passes)))());

    [Fact]
    public async Task TheValuesAreCheckedAgainstTheNewestVersionAsTheCaller()
    {
        var gateway = DynamicFields();

        var check = await Form(gateway).CheckAsync(Values, Ct);

        check.ShouldBeOfType<FormCheck.Valid>().Version.ShouldBe(5);
        gateway.Requests.Select(r => r.Path).ShouldBe([DynamicFieldsProposalForm.FormPath, DynamicFieldsProposalForm.ValidatePath]);
        gateway.Requests.ShouldAllBe(r => r.Authorization == "Bearer caller-token" && r.Tenant == "acme");
        var body = JsonDocument.Parse(gateway.Requests[1].Body!).RootElement;
        body.GetProperty("field").GetString().ShouldBe("proposal.default");
        body.GetProperty("fieldVersion").GetInt32().ShouldBe(5);
        body.GetProperty("content").GetProperty("title").GetString().ShouldBe("A story");
    }

    [Fact]
    public async Task DynamicFieldsProblemsComeBack()
    {
        var gateway = DynamicFields(report: () => Json("""{ "valid": false, "issues": [{ "path": "/content/body", "message": "Required." }] }"""));

        var check = await Form(gateway).CheckAsync(Values, Ct);

        check.ShouldBeOfType<FormCheck.Invalid>().Problems.ShouldBe([new ProposalProblem("/content/body", "Required.")]);
    }

    [Fact]
    public async Task AnInvalidReportWithoutIssuesStillFails()
    {
        var check = await Form(DynamicFields(report: () => Json("""{ "valid": false }"""))).CheckAsync(Values, Ct);

        check.ShouldBeOfType<FormCheck.Invalid>().Problems.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("Field 'proposal.default' was not found.")]
    [InlineData("Field 'proposal.default' has not been published.")]
    public async Task DynamicFieldsOwn404MeansTheFormIsNotPublished(string detail)
    {
        var gateway = DynamicFields(version: () => Json($$"""{ "status": 404, "detail": "{{detail}}" }""", HttpStatusCode.NotFound,
            "application/problem+json"));

        (await Form(gateway).CheckAsync(Values, Ct)).ShouldBeOfType<FormCheck.NotPublished>();
    }

    [Theory]
    [InlineData(404, "Not Found", "text/plain")]
    [InlineData(404, """{ "detail": "Module 'dynamicfields' is not active." }""", "application/problem+json")]
    [InlineData(401, "", "text/plain")]
    [InlineData(403, "", "text/plain")]
    [InlineData(500, "", "text/plain")]
    [InlineData(503, "", "text/plain")]
    [InlineData(200, "<html></html>", "text/html")]
    [InlineData(200, "{}", "application/json")]
    [InlineData(200, """{ "field": { "key": "other", "version": 1 } }""", "application/json")]
    [InlineData(200, "not json", "application/json")]
    public async Task AnyOtherAnswerAboutTheFormIsUnavailable(int status, string body, string type)
    {
        var gateway = DynamicFields(version: () => Json(body, (HttpStatusCode)status, type));

        await Should.ThrowAsync<ProposalFormUnavailableException>(() => Form(gateway).CheckAsync(Values, Ct));
        gateway.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(404, """{ "detail": "Field 'proposal.default' was not found." }""")]
    [InlineData(500, Passes)]
    [InlineData(200, "{}")]
    [InlineData(200, "null")]
    [InlineData(200, "not json")]
    [InlineData(200, """{ "issues": [] }""")]
    public async Task AReportThatDoesNotSayValidNeverPasses(int status, string body)
    {
        var gateway = DynamicFields(report: () => Json(body, (HttpStatusCode)status, "application/problem+json"));

        await Should.ThrowAsync<ProposalFormUnavailableException>(() => Form(gateway).CheckAsync(Values, Ct));
    }

    [Fact]
    public async Task ADeadOrSlowGatewayIsUnavailable()
    {
        await Should.ThrowAsync<ProposalFormUnavailableException>(() =>
            Form(new FakeGateway(_ => throw new HttpRequestException("refused"))).CheckAsync(Values, Ct));
        await Should.ThrowAsync<ProposalFormUnavailableException>(() =>
            Form(new FakeGateway(_ => throw new TaskCanceledException("timeout"))).CheckAsync(Values, Ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("file:///etc")]
    public async Task WithoutAUsableGatewayAddressBothAreUnavailable(string url)
    {
        var gateway = DynamicFields();

        await Should.ThrowAsync<ProposalFormUnavailableException>(() => Form(gateway, url).CheckAsync(Values, Ct));
        await Should.ThrowAsync<UnitLookupUnavailableException>(() => Units(gateway, url).FindAsync(Guid.NewGuid(), Ct));
        gateway.Requests.ShouldBeEmpty();
    }

    private static OrganizationUnitLookup Units(FakeGateway gateway, string url = "http://gateway") =>
        new(new HttpClient(gateway), Caller(), Substitute.For<ITenantContext>(), Settings(url));

    private static string Unit(Guid id, bool inTenant) => $$"""
        { "id": "{{id}}", "orgId": "{{Guid.Empty}}", "parentId": null, "typeKey": "section", "nameEn": "News", "nameAr": "News",
          "path": "/{{id:N}}", "inTenant": {{(inTenant ? "true" : "false")}}, "state": "Active", "categories": [], "version": 1 }
        """;

    [Fact]
    public async Task AUnitOfTheTenantIsFoundAsTheCaller()
    {
        var id = Guid.NewGuid();
        var gateway = new FakeGateway(_ => Json(Unit(id, inTenant: true)));

        var unit = await Units(gateway).FindAsync(id, Ct);

        var found = unit.ShouldNotBeNull();
        (found.Id, found.Path, found.TypeKey, found.NameEn).ShouldBe((id, $"/{id:N}", "section", "News"));
        found.Categories.ShouldNotBeNull().ShouldBeEmpty();
        var request = gateway.Requests.ShouldHaveSingleItem();
        request.Path.ShouldBe($"/api/organization/local/units/{id}");
        request.Authorization.ShouldBe("Bearer caller-token");
        request.Tenant.ShouldBe("acme");
    }

    [Fact]
    public async Task AnUnknownUnitOrOneOutsideTheTenantIsNone()
    {
        var id = Guid.NewGuid();

        (await Units(new FakeGateway(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).FindAsync(id, Ct)).ShouldBeNull();
        (await Units(new FakeGateway(_ => Json(Unit(id, inTenant: false)))).FindAsync(id, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task AnUnreachableDirectoryThrows()
    {
        await Should.ThrowAsync<UnitLookupUnavailableException>(() =>
            Units(new FakeGateway(_ => new HttpResponseMessage(HttpStatusCode.BadGateway))).FindAsync(Guid.NewGuid(), Ct));
        await Should.ThrowAsync<UnitLookupUnavailableException>(() =>
            Units(new FakeGateway(_ => Json("not json"))).FindAsync(Guid.NewGuid(), Ct));
    }
}
