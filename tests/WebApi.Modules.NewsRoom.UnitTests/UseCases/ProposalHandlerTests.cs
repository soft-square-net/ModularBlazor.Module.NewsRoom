using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;
using static soft.square.net.WebApi.Modules.NewsRoom.UnitTests.UseCases.ProposalWorld;

namespace soft.square.net.WebApi.Modules.NewsRoom.UnitTests.UseCases;

/// <summary>The use cases: who may do what, on which unit, and what each failure becomes.</summary>
public class ProposalHandlerTests
{
    private readonly ProposalWorld _world = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ValueTask<Result<ProposalDto>> Create(Guid unit) =>
        new CreateProposalHandler(_world.Repository, _world.Access, _world.Clock)
            .Handle(new CreateProposalCommand(unit, Json("{}"), null), Ct);

    private ValueTask<Result<ProposalDto>> Submit(int version) =>
        new SubmitProposalHandler(_world.Repository, _world.Access, _world.Form, _world.Clock, NullLogger<SubmitProposalHandler>.Instance)
            .Handle(new SubmitProposalCommand(1, version), Ct);

    private ValueTask<Result<ProposalDto>> Return(int version, string? note) =>
        new ReturnProposalHandler(_world.Repository, _world.Access, _world.Clock).Handle(new ReturnProposalCommand(1, version, note), Ct);

    private ValueTask<Result<ProposalDto>> Cancel(int version) =>
        new CancelProposalHandler(_world.Repository, _world.Access, _world.Clock).Handle(new CancelProposalCommand(1, version, null), Ct);

    private Task Saved(int times) => _world.Repository.Received(times).UpdateAsync(Arg.Any<Proposal>(), Arg.Any<CancellationToken>());

    [Fact]
    public async Task AGrantOnAParentUnitLetsTheCallerProposeBelowIt()
    {
        _world.Grant(NewsRoomPermissions.Propose, Department);

        var result = await Create(Section);

        result.IsSuccess.ShouldBeTrue();
        result.Value.UnitPath.ShouldBe(SectionPath);
        result.Value.State.ShouldBe("Draft");
    }

    [Fact]
    public async Task CreatingElsewhereIsForbidden()
    {
        _world.Grant(NewsRoomPermissions.Propose, Guid.NewGuid());

        (await Create(Section)).Status.ShouldBe(ResultStatus.Forbidden);
    }

    [Fact]
    public async Task AnUnknownUnitIsInvalidAndAnUnreachableDirectoryIsUnavailable()
    {
        _world.Grant(NewsRoomPermissions.Propose, Department);
        (await Create(Guid.NewGuid())).Status.ShouldBe(ResultStatus.Invalid);

        _world.Units.FindAsync(Section, Arg.Any<CancellationToken>())
            .Returns<Task<UnitInfo?>>(_ => throw new UnitLookupUnavailableException("down"));
        (await Create(Section)).Status.ShouldBe(ResultStatus.Unavailable);
        await _world.Repository.DidNotReceive().AddAsync(Arg.Any<Proposal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmittingStoresTheFormVersionTheValuesPassed()
    {
        _world.Grant(NewsRoomPermissions.Propose, Department).StoreDraft();

        var result = await Submit(1);

        result.Value.State.ShouldBe("Submitted");
        result.Value.FormVersion.ShouldBe(3);
        await Saved(1);
    }

    [Fact]
    public async Task WhenDynamicFieldsCannotAnswerNothingPasses()
    {
        var proposal = _world.Grant(NewsRoomPermissions.Propose, Department).StoreDraft();
        _world.Form.CheckAsync(Arg.Any<JsonElement>(), Arg.Any<CancellationToken>())
            .Returns<Task<FormCheck>>(_ => throw new ProposalFormUnavailableException("down"));

        (await Submit(1)).Status.ShouldBe(ResultStatus.Unavailable);
        proposal.State.ShouldBe(ProposalState.Draft);
        await Saved(0);
    }

    [Fact]
    public async Task InvalidValuesKeepDynamicFieldsProblems()
    {
        _world.Grant(NewsRoomPermissions.Propose, Department).StoreDraft();
        _world.Form.CheckAsync(Arg.Any<JsonElement>(), Arg.Any<CancellationToken>())
            .Returns(new FormCheck.Invalid([new ProposalProblem("/content/body", "Required.")]));

        var result = await Submit(1);

        result.Status.ShouldBe(ResultStatus.Invalid);
        ProblemErrors.Of(result).ShouldBe([new ProposalProblem("/content/body", "Required.")]);
        await Saved(0);
    }

    [Fact]
    public async Task ATitleIsNeededEvenWhenTheTenantsFormDoesNotAsk()
    {
        _world.Grant(NewsRoomPermissions.Propose, Department).StoreDraft("{}");

        var result = await Submit(1);

        ProblemErrors.Of(result).ShouldHaveSingleItem().Path.ShouldBe("/content/title");
        await Saved(0);
    }

    [Fact]
    public async Task AMissingFormIsAConflictThatSaysWhatToDo()
    {
        _world.Grant(NewsRoomPermissions.Propose, Department).StoreDraft();
        _world.Form.CheckAsync(Arg.Any<JsonElement>(), Arg.Any<CancellationToken>()).Returns(new FormCheck.NotPublished());

        var result = await Submit(1);

        result.Status.ShouldBe(ResultStatus.Conflict);
        result.Errors.ShouldHaveSingleItem().ShouldContain(Proposal.FormKey);
    }

    [Fact]
    public async Task ASubmittedProposalIsNotCheckedAgain()
    {
        var proposal = _world.Grant(NewsRoomPermissions.Propose, Department).StoreSubmitted();

        (await Submit(proposal.Version)).Status.ShouldBe(ResultStatus.Conflict);
        await _world.Form.DidNotReceive().CheckAsync(Arg.Any<JsonElement>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmittingNeedsTheRightToProposeInTheUnitStill()
    {
        _world.StoreDraft();

        (await Submit(1)).Status.ShouldBe(ResultStatus.Forbidden);
    }

    [Fact]
    public async Task AStaleVersionIsAConflict()
    {
        _world.Grant(NewsRoomPermissions.Propose, Department).StoreDraft();

        (await Submit(7)).Status.ShouldBe(ResultStatus.Conflict);
        await Saved(0);
    }

    [Fact]
    public async Task AModeratorOfAParentUnitReturnsAProposal()
    {
        var proposal = _world.SignInAs("desk").Grant(NewsRoomPermissions.Moderate, Department).StoreSubmitted();

        (await Return(proposal.Version, " ")).Status.ShouldBe(ResultStatus.Invalid);
        var result = await Return(proposal.Version, "More detail");

        result.Value.State.ShouldBe("Returned");
        result.Value.DecisionNote.ShouldBe("More detail");
    }

    [Fact]
    public async Task SomeoneWhoModeratesElsewhereSeesNothing()
    {
        var proposal = _world.SignInAs("desk").Grant(NewsRoomPermissions.Moderate, Guid.NewGuid()).StoreSubmitted();

        (await Cancel(proposal.Version)).Status.ShouldBe(ResultStatus.NotFound);
        (await new GetProposalHandler(_world.Reads, _world.Access).Handle(new GetProposalQuery(1), Ct))
            .Status.ShouldBe(ResultStatus.NotFound);
        proposal.State.ShouldBe(ProposalState.Submitted);
    }

    [Fact]
    public async Task AnAuthorCannotDecideWithoutTheModeratorsPermission()
    {
        var proposal = _world.Grant(NewsRoomPermissions.Propose, Department).StoreSubmitted();

        (await Cancel(proposal.Version)).Status.ShouldBe(ResultStatus.Forbidden);
    }

    [Fact]
    public async Task ADraftIsOnlyItsAuthors()
    {
        _world.SignInAs("desk").GrantScope(NewsRoomPermissions.Moderate, "tenant").StoreDraft();

        (await new GetProposalHandler(_world.Reads, _world.Access).Handle(new GetProposalQuery(1), Ct))
            .Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task OnlyTheAuthorDeletesADraft()
    {
        var proposal = _world.StoreDraft();

        var result = await new DeleteProposalHandler(_world.Repository, _world.Access)
            .Handle(new DeleteProposalCommand(1, proposal.Version), Ct);

        result.IsSuccess.ShouldBeTrue();
        await _world.Repository.Received(1).DeleteAsync(proposal, Arg.Any<CancellationToken>());

        var other = await new DeleteProposalHandler(_world.Repository, new ProposalWorld().SignInAs("x").Access)
            .Handle(new DeleteProposalCommand(1, proposal.Version), Ct);
        other.Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task MovingToAnotherUnitNeedsTheRightToProposeThere()
    {
        var proposal = _world.Grant(NewsRoomPermissions.Propose, Section).StoreDraft();
        var elsewhere = Guid.NewGuid();
        _world.Units.FindAsync(elsewhere, Arg.Any<CancellationToken>()).Returns(new UnitInfo(elsewhere, $"/x/{elsewhere:N}"));
        var handler = new EditProposalHandler(_world.Repository, _world.Access, _world.Clock);

        var result = await handler.Handle(new EditProposalCommand(1, proposal.Version, elsewhere, Json("{}"), null), Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        proposal.UnitId.ShouldBe(Section);
    }

    [Fact]
    public async Task TheQueueIsLimitedToTheModeratedUnits()
    {
        _world.Grant(NewsRoomPermissions.Moderate, Department).GrantScope(NewsRoomPermissions.Moderate, "section:abc");

        (await _world.Access.UnitIdsAsync(NewsRoomPermissions.Moderate, Ct)).ShouldBe([$"{Department:N}"]);
        _world.GrantScope(NewsRoomPermissions.Moderate, "tenant");
        (await _world.Access.UnitIdsAsync(NewsRoomPermissions.Moderate, Ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData("draft", 1, 20)]
    [InlineData("nonsense", 1, 20)]
    [InlineData("1", 1, 20)]
    [InlineData(null, 0, 20)]
    [InlineData(null, 1, 1000)]
    public async Task ABadQueueRequestIsInvalid(string? state, int page, int pageSize)
    {
        var handler = new ListProposalQueueHandler(_world.Reads, _world.Access, Options.Create(new NewsRoomOptions()));

        var result = await handler.Handle(new ListProposalQueueQuery(state, null, page, pageSize), Ct);

        result.Status.ShouldBe(ResultStatus.Invalid);
    }
}
