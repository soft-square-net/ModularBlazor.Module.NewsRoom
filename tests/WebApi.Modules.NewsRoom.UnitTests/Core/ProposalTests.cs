using System.Text.Json;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UnitTests.Core;

/// <summary>The proposal's state machine, author rule and content rules.</summary>
public class ProposalTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Unit = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string Path = $"/11111111111111111111111111111111/{Unit:N}";

    private static IReadOnlyList<IDomainEvent> Raised(Proposal proposal) => ((IHasDomainEvents)proposal).TakeDomainEvents();

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static Proposal Draft(string values = """{ "title": " A story ", "body": "<p>why</p>" }""") =>
        Proposal.Create("author", Unit, Path, Json(values), ["politics", " economy ", "politics"], Now);

    private static Proposal Submitted()
    {
        var proposal = Draft();
        proposal.Submit("author", 1, Now);
        return proposal;
    }

    /// <summary>A proposal in <paramref name="state"/>, reached through the aggregate's own actions.</summary>
    private static Proposal In(ProposalState state)
    {
        if (state == ProposalState.Draft) return Draft();
        var proposal = Submitted();
        if (state == ProposalState.Returned) proposal.Return("desk", "More detail", Now);
        if (state == ProposalState.Cancelled) proposal.Cancel("desk", null, Now);
        if (state == ProposalState.Approved) proposal.Approve("desk", null, Now);
        proposal.State.ShouldBe(state);
        return proposal;
    }

    [Fact]
    public void ADraftKeepsItsValuesTitleAndCategories()
    {
        var proposal = Draft();

        proposal.State.ShouldBe(ProposalState.Draft);
        proposal.Title.ShouldBe("A story");
        proposal.SuggestedCategories.ShouldBe(["politics", "economy"]);
        proposal.ValuesJson.ShouldContain("<p>why</p>");
        proposal.Version.ShouldBe(1);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "title": "  " }""")]
    [InlineData("""{ "title": 7 }""")]
    public void ADraftMayLackATitleButCannotBeSubmittedWithoutOne(string values)
    {
        var proposal = Draft(values);

        proposal.Title.ShouldBeNull();
        Should.Throw<DomainException>(() => proposal.Submit("author", 1, Now));
        proposal.State.ShouldBe(ProposalState.Draft);
    }

    [Fact]
    public void BadContentIsRefused()
    {
        Should.Throw<DomainException>(() => Draft("[1]"));
        Should.Throw<DomainException>(() => Draft($$"""{ "title": "{{new string('x', Proposal.TitleMaxLength + 1)}}" }"""));
        Should.Throw<DomainException>(() => Draft($$"""{ "body": "{{new string('x', Proposal.ValuesMaxLength)}}" }"""));
        Should.Throw<DomainException>(() => Proposal.Create("author", Guid.Empty, Path, Json("{}"), null, Now));
        Should.Throw<DomainException>(() => Proposal.Create("author", Unit, Path, Json("{}"), ["a\nb"], Now));
        Should.Throw<DomainException>(() => Proposal.Create("author", Unit, Path, Json("{}"),
            [.. Enumerable.Range(0, Proposal.MaxCategories + 1).Select(i => $"c{i}")], Now));
    }

    [Fact]
    public void SubmittingRaisesTheEventWithWhatWasSubmitted()
    {
        var proposal = Submitted();

        proposal.State.ShouldBe(ProposalState.Submitted);
        proposal.FormVersion.ShouldBe(1);
        proposal.SubmittedAt.ShouldBe(Now);
        var raised = Raised(proposal).OfType<ProposalWasSubmitted>().ShouldHaveSingleItem();
        raised.Title.ShouldBe("A story");
        raised.Version.ShouldBe(proposal.Version);
        raised.Resubmitted.ShouldBeFalse();
    }

    [Fact]
    public void AReturnedProposalIsEditedAndSubmittedAgain()
    {
        var proposal = In(ProposalState.Returned);
        proposal.DecisionNote.ShouldBe("More detail");

        proposal.Edit("author", Unit, Path, Json("""{ "title": "Better" }"""), null, Now);
        proposal.Submit("author", 2, Now);

        proposal.State.ShouldBe(ProposalState.Submitted);
        proposal.DecisionNote.ShouldBeNull();
        proposal.DecidedBy.ShouldBeNull();
        Raised(proposal).OfType<ProposalWasSubmitted>().Last().Resubmitted.ShouldBeTrue();
    }

    [Theory]
    [InlineData(ProposalState.Submitted)]
    [InlineData(ProposalState.Approved)]
    [InlineData(ProposalState.Cancelled)]
    public void TheAuthorCannotChangeItOnceItLeftTheirHands(ProposalState state)
    {
        var proposal = In(state);
        var version = proposal.Version;

        Should.Throw<DomainException>(() => proposal.Edit("author", Unit, Path, Json("{}"), null, Now));
        Should.Throw<DomainException>(() => proposal.Submit("author", 1, Now));
        Should.Throw<DomainException>(() => proposal.CheckCanDelete("author"));
        proposal.Version.ShouldBe(version);
    }

    [Theory]
    [InlineData(ProposalState.Draft)]
    [InlineData(ProposalState.Returned)]
    [InlineData(ProposalState.Approved)]
    [InlineData(ProposalState.Cancelled)]
    public void OnlyASubmittedProposalIsDecided(ProposalState state)
    {
        var proposal = In(state);

        Should.Throw<DomainException>(() => proposal.Return("desk", "note", Now));
        Should.Throw<DomainException>(() => proposal.Cancel("desk", null, Now));
        Should.Throw<DomainException>(() => proposal.Approve("desk", null, Now));
        proposal.State.ShouldBe(state);
    }

    [Theory]
    [InlineData(ProposalState.Returned)]
    [InlineData(ProposalState.Cancelled)]
    [InlineData(ProposalState.Approved)]
    public void ADecisionRaisesItsEvent(ProposalState decision)
    {
        var raised = Raised(In(decision)).OfType<ProposalWasDecided>().ShouldHaveSingleItem();

        raised.Decision.ShouldBe(decision);
        raised.DecidedBy.ShouldBe("desk");
    }

    [Fact]
    public void AReturnNeedsANote() =>
        Should.Throw<DomainException>(() => Submitted().Return("desk", " ", Now));

    [Fact]
    public void OnlyTheAuthorActsForTheAuthor()
    {
        var proposal = Draft();

        Should.Throw<DomainException>(() => proposal.Edit("someone", Unit, Path, Json("{}"), null, Now));
        Should.Throw<DomainException>(() => proposal.Submit("someone", 1, Now));
        Should.Throw<DomainException>(() => proposal.CheckCanDelete("someone"));
        Should.NotThrow(() => proposal.CheckCanDelete("author"));
    }

    [Fact]
    public void AUnitMoveRebasesThePathWithoutChangingTheVersion()
    {
        var proposal = Draft();
        const string root = "/11111111111111111111111111111111";

        proposal.RebaseUnit(root + "/other", root + "/x").ShouldBeFalse();
        proposal.RebaseUnit(Path[..^1], root + "/x").ShouldBeFalse(); // a prefix of the id is not the unit
        proposal.RebaseUnit(Path, $"{root}/33333333333333333333333333333333/{Unit:N}").ShouldBeTrue();

        proposal.UnitPath.ShouldBe($"{root}/33333333333333333333333333333333/{Unit:N}");
        proposal.Version.ShouldBe(1);
    }
}
