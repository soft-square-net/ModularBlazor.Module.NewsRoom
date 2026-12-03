using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Access;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;

/// <summary>What the API gives the pages so they offer only what will be accepted.</summary>
public sealed class PageSupportTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<MyAccess> MineAsync(string user)
    {
        _world.User = user;
        return (await _world.RequestAsync(r => new GetMyAccessHandler(r.ProposalAccess, r.WorkflowAccess).Handle(new GetMyAccessQuery(), Ct))).Value;
    }

    [Fact]
    public async Task TheCallersAccessSaysWhereEachPermissionIsHeld()
    {
        _world.Grant("desk", NewsRoomPermissions.Moderate, $"unit:{Politics:N}");
        _world.Grant("desk", NewsRoomPermissions.Moderate, $"unit:{Sport:N}");
        _world.Grant("desk", NewsRoomPermissions.Propose);

        var mine = await MineAsync("desk");

        mine.UserId.ShouldBe("desk");
        mine.Permissions.Select(p => p.Permission)
            .ShouldBe([NewsRoomPermissions.Propose, NewsRoomPermissions.Moderate], ignoreOrder: true);
        var propose = mine.Permissions.Single(p => p.Permission == NewsRoomPermissions.Propose);
        propose.TenantWide.ShouldBeTrue();
        propose.UnitIds.ShouldBeEmpty();
        var moderate = mine.Permissions.Single(p => p.Permission == NewsRoomPermissions.Moderate);
        moderate.TenantWide.ShouldBeFalse();
        moderate.UnitIds.ShouldBe([Politics, Sport], ignoreOrder: true);

        (await MineAsync("nobody")).Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task AChosenSectionIsCheckedForAWorkflowEvenWhenItServesNoCategory()
    {
        IReadOnlyList<UnitInfo> units =
        [
            new(Politics, PathOf(Politics), "section", [], ["politics"]),
            new(Sport, PathOf(Sport), "section", [], ["sport"]),
        ];
        _world.Units.ListAsync(Arg.Any<CancellationToken>()).Returns(units);
        foreach (var unit in units) _world.Units.FindAsync(unit.Id, Arg.Any<CancellationToken>()).Returns(unit);

        async Task<IReadOnlyList<SectionSuggestion>> Suggest(Guid? section) =>
            (await _world.RequestAsync(r => new SuggestSectionsHandler(r.Bindings, _world.Units, _world.Terms,
                    Microsoft.Extensions.Options.Options.Create(_world.Options), NullLogger<SuggestSectionsHandler>.Instance)
                .Handle(new SuggestSectionsQuery(["politics"], "post.news", section), Ct))).Value;

        (await Suggest(null)).Select(s => s.UnitId).ShouldBe([Politics]);
        var asked = await Suggest(Sport);
        asked.Select(s => s.UnitId).ShouldBe([Politics, Sport]);
        asked[1].Matched.ShouldBeEmpty();
        asked[1].ServesEveryCategory.ShouldBeFalse();
        asked[1].HasBinding.ShouldBe(false);
    }

    [Fact]
    public void TheListOfProposalsCarriesTheModeratorsNote()
    {
        var proposal = Proposal.Create("author", Department, DepartmentPath,
            JsonDocument.Parse("""{ "title": "A story" }""").RootElement.Clone(), [], Start);
        ProposalSummaryDto.From(proposal).DecisionNote.ShouldBeNull();
        proposal.Submit("author", 1, Start);
        proposal.Return("moderator", "Add a source.", Start);

        ProposalSummaryDto.From(proposal).DecisionNote.ShouldBe("Add a source.");
    }
}
