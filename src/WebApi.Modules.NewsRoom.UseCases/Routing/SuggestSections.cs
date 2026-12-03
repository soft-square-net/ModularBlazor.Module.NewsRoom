using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

/// <summary>The Sections that could produce a post of these categories, for a moderator's approval.</summary>
/// <param name="SectionId">A Section to answer about too, whether it serves a category or not.</param>
public sealed record SuggestSectionsQuery(IReadOnlyList<string>? Categories, string? PostKind, Guid? SectionId = null)
    : IQuery<Result<IReadOnlyList<SectionSuggestion>>>;

/// <summary>
/// A Section that serves at least one of the categories. <see cref="Matched"/> are those it lists (by id, or by the
/// Taxonomies term the category points to);
/// <see cref="ServesEveryCategory"/> says it holds the wildcard instead. <see cref="HasBinding"/> is null without a post
/// kind, else whether a workflow is bound for that kind there.
/// </summary>
public sealed record SectionSuggestion(Guid UnitId, string UnitPath, string NameEn, string NameAr, IReadOnlyList<string> Matched,
    bool ServesEveryCategory, bool? HasBinding);

public sealed class SuggestSectionsHandler(IReadRepository<WorkflowBinding> bindings, IUnitLookup units, CategoryTerms terms,
    IOptions<NewsRoomOptions> options, ILogger<SuggestSectionsHandler> log)
    : IQueryHandler<SuggestSectionsQuery, Result<IReadOnlyList<SectionSuggestion>>>
{
    public async ValueTask<Result<IReadOnlyList<SectionSuggestion>>> Handle(SuggestSectionsQuery query, CancellationToken ct)
    {
        var categories = (query.Categories ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal).ToList();
        if (categories.Count == 0 || categories.Count > Proposal.MaxCategories)
            return Result<IReadOnlyList<SectionSuggestion>>.Invalid(
                new ValidationError("categories", $"Name 1 to {Proposal.MaxCategories} categories."));

        var tenant = await units.RequireUnitsAsync(log, ct);
        if (!tenant.IsSuccess) return tenant.As<IReadOnlyList<SectionSuggestion>>();

        var kind = string.IsNullOrWhiteSpace(query.PostKind) ? null : query.PostKind.Trim();
        var bound = kind is null ? [] : await bindings.ListAsync(new BindingsOfKindSpec(BindingKind.Post, kind), ct);
        var keysOf = await terms.KeysAsync(ct);
        return Result.Success(Rank(tenant.Value, options.Value.SectionTypeKey, categories,
            unit => kind is null ? null : WorkflowBinding.Nearest(bound, unit.Path) is not null, query.SectionId, keysOf));
    }

    /// <summary>Best first: the most listed categories, a wildcard Section after those that list one, then by path.</summary>
    public static IReadOnlyList<SectionSuggestion> Rank(IReadOnlyList<UnitInfo> units, string sectionTypeKey,
        IReadOnlyList<string> categories, Func<UnitInfo, bool?> hasBinding, Guid? alsoSection = null,
        Func<string, IReadOnlyList<string>>? keysOf = null) =>
    [
        .. units.Where(u => sectionTypeKey.Length == 0 || string.Equals(u.TypeKey, sectionTypeKey, StringComparison.OrdinalIgnoreCase))
            .Select(u => (Unit: u, All: UnitCategories.IsAll(u.Categories ?? []),
                Matched: categories.Where(c => (keysOf ?? CategoryTerms.IdOnly)(c).Any(k => u.Categories?.Contains(k, StringComparer.Ordinal) == true))
                    .ToList()))
            .Where(s => s.All || s.Matched.Count > 0 || s.Unit.Id == alsoSection)
            .OrderByDescending(s => s.Matched.Count).ThenBy(s => s.All).ThenBy(s => s.Unit.Path, StringComparer.Ordinal)
            .Select(s => new SectionSuggestion(s.Unit.Id, s.Unit.Path, s.Unit.NameEn ?? "", s.Unit.NameAr ?? "", s.Matched, s.All,
                hasBinding(s.Unit)))
    ];
}
