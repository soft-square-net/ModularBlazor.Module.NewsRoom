using System.Net;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Http;

/// <summary>What reconciliation reads from Shifts and Content: the JSON their APIs answer, as their source writes it.</summary>
public sealed class WorkloadSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly IOptions<NewsRoomOptions> Options_ =
        Options.Create(new NewsRoomOptions { ApiBaseUrl = "http://gateway/" });

    private static ITenantContext Tenant()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns("acme");
        return tenant;
    }

    [Fact]
    public async Task ShiftsAreReadAsSnapshotsAsTheCaller()
    {
        var gateway = new FakeGateway(_ => FakeGateway.Json("""
            [ { "id": 4, "sectionId": null, "section": "Politics", "categories": [], "startsAt": "2026-11-28T09:00:00+00:00",
                "endsAt": "2026-11-28T17:00:00+00:00", "published": true, "running": true, "checkedOutAt": null, "grantSource": "x",
                "rota": [ { "userId": "amal", "roleKey": "writer", "isLead": false, "status": "present",
                            "checkedInAt": "2026-11-28T09:01:00+00:00", "checkedOutAt": null, "checkedOutAutomatically": false } ],
                "unitId": "33333333-3333-3333-3333-333333333333", "ended": false, "endedAt": null } ]
            """));

        var shifts = await new ShiftsApiSource(new HttpClient(gateway), FakeGateway.Caller(), Tenant(), Options_)
            .ListAsync(new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero), Ct);

        var shift = shifts.ShouldHaveSingleItem();
        shift.ShiftId.ShouldBe(4);
        shift.UnitId.ShouldBe(Guid.Parse("33333333-3333-3333-3333-333333333333"));
        shift.UnitPath.ShouldBeNull();
        shift.EndedAt.ShouldBeNull();
        shift.Members.ShouldHaveSingleItem().CheckedInAt.ShouldNotBeNull();
        var asked = gateway.Requests.ShouldHaveSingleItem();
        asked.Path.ShouldBe("/api/shifts/shifts");
        asked.Authorization.ShouldBe("Bearer caller-token");
        asked.Tenant.ShouldBe("acme");
    }

    [Fact]
    public async Task AFullPageOfContentsIsNotTheWholeList()
    {
        var one = """{ "id": "99999999-9999-9999-9999-999999999999", "stage": "assigned", "assigneeId": "amal" }""";
        var count = 1;
        var gateway = new FakeGateway(_ => FakeGateway.Json($"[{string.Join(',', Enumerable.Repeat(one, count))}]"));
        var source = new ContentAssignmentsApi(new HttpClient(gateway), FakeGateway.Caller(), Tenant(), Options_);

        var some = await source.OfUserAsync("amal", Ct);
        some.Complete.ShouldBeTrue();
        some.Items.ShouldHaveSingleItem().Stage.ShouldBe("assigned");
        count = ContentAssignmentsApi.PageSize;
        (await source.OfUserAsync("amal", Ct)).Complete.ShouldBeFalse();
        gateway.Requests[0].Path.ShouldBe("/api/content/contents");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ARefusalOrAFailureIsUnavailable(HttpStatusCode status)
    {
        var gateway = new FakeGateway(_ => FakeGateway.Json("{}", status));

        await Should.ThrowAsync<SourceUnavailableException>(() =>
            new ContentAssignmentsApi(new HttpClient(gateway), FakeGateway.Caller(), Tenant(), Options_).OfUserAsync("amal", Ct));
    }

    [Fact]
    public async Task WithoutAGatewayNothingIsAsked() =>
        await Should.ThrowAsync<SourceUnavailableException>(() =>
            new ContentAssignmentsApi(new HttpClient(), FakeGateway.Caller(), Tenant(), Options.Create(new NewsRoomOptions()))
                .OfUserAsync("amal", Ct));
}
