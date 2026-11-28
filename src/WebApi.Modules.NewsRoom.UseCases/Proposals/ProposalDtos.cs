using System.Text.Json;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>A proposal in a list. <see cref="State"/> is Draft, Submitted, Returned, Approved or Cancelled.</summary>
public sealed record ProposalSummaryDto(int Id, string? Title, string State, string AuthorId, Guid UnitId,
    IReadOnlyList<string> SuggestedCategories, DateTimeOffset UpdatedAt, DateTimeOffset? SubmittedAt, int Version,
    string? DecisionNote = null)
{
    public static ProposalSummaryDto From(Proposal p) =>
        new(p.Id, p.Title, p.State.ToString(), p.AuthorId, p.UnitId, p.SuggestedCategories, p.UpdatedAt, p.SubmittedAt, p.Version,
            p.DecisionNote);
}

/// <summary>
/// A proposal with its form values (<see cref="Values"/>, the <c>proposal.default</c> content). <see cref="Version"/> goes
/// back with every change.
/// </summary>
public sealed record ProposalDto(int Id, string? Title, string State, string AuthorId, Guid UnitId, string UnitPath, JsonElement Values,
    IReadOnlyList<string> SuggestedCategories, int? FormVersion, DateTimeOffset? SubmittedAt, string? DecidedBy, DateTimeOffset? DecidedAt,
    string? DecisionNote, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version)
{
    public static ProposalDto From(Proposal p) =>
        new(p.Id, p.Title, p.State.ToString(), p.AuthorId, p.UnitId, p.UnitPath, Parse(p.ValuesJson), p.SuggestedCategories,
            p.FormVersion, p.SubmittedAt, p.DecidedBy, p.DecidedAt, p.DecisionNote, p.CreatedAt, p.UpdatedAt, p.Version);

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

/// <summary>One page of proposals and the total across all pages.</summary>
public sealed record ProposalPage(IReadOnlyList<ProposalSummaryDto> Items, int Page, int PageSize, int Total);
