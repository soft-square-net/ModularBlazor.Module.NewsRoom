using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UnitTests.UseCases;

/// <summary>
/// What the proposal handlers need: one stored proposal, the caller's grants (permission to scopes), the units and the
/// form. The caller is <c>author</c> until <see cref="SignInAs"/> says otherwise.
/// </summary>
public sealed class ProposalWorld
{
    public static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    public static readonly Guid Department = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid Section = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly string DepartmentPath = $"/11111111111111111111111111111111/{Department:N}";
    public static readonly string SectionPath = $"{DepartmentPath}/{Section:N}";

    private readonly Dictionary<string, List<string>> _grants = [];

    public IRepository<Proposal> Repository { get; } = Substitute.For<IRepository<Proposal>>();
    public IReadRepository<Proposal> Reads { get; } = Substitute.For<IReadRepository<Proposal>>();
    public IAccessScopes Scopes { get; } = Substitute.For<IAccessScopes>();
    public IUnitLookup Units { get; } = Substitute.For<IUnitLookup>();
    public IProposalForm Form { get; } = Substitute.For<IProposalForm>();
    public TestClock Clock { get; } = new(Now);
    public ProposalAccess Access { get; }
    public Proposal? Stored { get; set; }

    public ProposalWorld()
    {
        Scopes.UserId.Returns("author");
        Scopes.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => _grants.TryGetValue(call.ArgAt<string>(0), out var held)
                             && held.Any(s => s == "tenant" || call.ArgAt<IReadOnlyCollection<string>>(1).Contains(s)));
        Scopes.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => _grants.TryGetValue(call.ArgAt<string>(0), out var held) ? held : new List<string>());
        Units.FindAsync(Section, Arg.Any<CancellationToken>()).Returns(new UnitInfo(Section, SectionPath));
        Form.CheckAsync(Arg.Any<JsonElement>(), Arg.Any<CancellationToken>()).Returns(new FormCheck.Valid(3));
        Repository.FirstOrDefaultAsync(Arg.Any<ProposalByIdSpec>(), Arg.Any<CancellationToken>()).Returns(_ => Stored);
        Repository.AddAsync(Arg.Any<Proposal>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Proposal>());
        Reads.FirstOrDefaultAsync(Arg.Any<ProposalByIdSpec>(), Arg.Any<CancellationToken>()).Returns(_ => Stored);
        Access = new ProposalAccess(Scopes, Units, NullLogger<ProposalAccess>.Instance);
    }

    public ProposalWorld SignInAs(string user)
    {
        Scopes.UserId.Returns(user);
        return this;
    }

    /// <summary>Grants the caller a permission on a unit (and so below it).</summary>
    public ProposalWorld Grant(string permission, Guid unit) => GrantScope(permission, $"unit:{unit:N}");

    public ProposalWorld GrantScope(string permission, string scope)
    {
        if (!_grants.TryGetValue(permission, out var held)) _grants[permission] = held = [];
        held.Add(scope);
        return this;
    }

    public static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>Stores a draft of <c>author</c> in the Section.</summary>
    public Proposal StoreDraft(string values = """{ "title": "A story" }""") =>
        Stored = Proposal.Create("author", Section, SectionPath, Json(values), null, Now);

    public Proposal StoreSubmitted()
    {
        var proposal = StoreDraft();
        proposal.Submit("author", 1, Now);
        return proposal;
    }
}
