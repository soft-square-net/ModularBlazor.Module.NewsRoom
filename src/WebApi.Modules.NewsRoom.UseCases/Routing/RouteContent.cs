using Microsoft.Extensions.Logging;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.RoutingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

/// <summary>Which unit makes a content of a kind, for these categories.</summary>
public sealed record RouteContentQuery(string? ContentKind, IReadOnlyList<string>? Categories) : IQuery<Result<RouteResult>>;

/// <summary>The unit and the rule that led to it; all null when no rule leads to a unit.</summary>
public sealed record RouteResult(Guid? UnitId, string? UnitPath, int? RuleId);

/// <summary>The choice itself, apart from where rules and units come from.</summary>
public static class UnitRouting
{
    /// <summary>
    /// The first rule that leads to a unit. A rule naming a unit is taken when the tenant still has that unit. A rule naming
    /// a tag takes the first unit (by path) with the tag that serves one of the categories (by the category's id or its
    /// Taxonomies term: <paramref name="keysOf"/>); without categories, the first with the tag.
    /// </summary>
    /// <param name="units">The tenant's units, ordered by path.</param>
    /// <param name="keysOf">What a unit may list to serve a category (<see cref="CategoryTerms"/>); null: its id only.</param>
    public static RouteResult Choose(IEnumerable<RoutingRule> rules, IReadOnlyList<UnitInfo> units, string contentKind,
        IReadOnlyList<string> categories, Func<string, IReadOnlyList<string>>? keysOf = null)
    {
        keysOf ??= CategoryTerms.IdOnly;
        foreach (var rule in RoutingRule.InTryOrder(rules, contentKind))
        {
            var unit = rule.UnitId is { } id
                ? units.FirstOrDefault(u => u.Id == id)
                : units.FirstOrDefault(u => HasTag(u, rule.UnitTag!) && Serves(u, categories, keysOf));
            if (unit is not null) return new RouteResult(unit.Id, unit.Path, rule.Id);
        }
        return new RouteResult(null, null, null);
    }

    private static bool HasTag(UnitInfo unit, string tag) => unit.Tags?.Contains(tag, StringComparer.OrdinalIgnoreCase) == true;

    private static bool Serves(UnitInfo unit, IReadOnlyList<string> categories, Func<string, IReadOnlyList<string>> keysOf) =>
        categories.Count == 0 || categories.Any(c => keysOf(c).Any(k => UnitCategories.Covers(unit.Categories ?? [], k)));
}

public sealed class RouteContentHandler(IReadRepository<RoutingRule> rules, IUnitLookup units, CategoryTerms terms,
    ILogger<RouteContentHandler> log)
    : IQueryHandler<RouteContentQuery, Result<RouteResult>>
{
    public const int MaxCategories = 50;

    public async ValueTask<Result<RouteResult>> Handle(RouteContentQuery query, CancellationToken ct)
    {
        var kind = query.ContentKind?.Trim();
        if (string.IsNullOrEmpty(kind) || kind.Length > RoutingRule.KindMaxLength)
            return Result<RouteResult>.Invalid(new ValidationError("contentKind", "Name the content kind."));
        var categories = (query.Categories ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim())
            .Distinct(StringComparer.Ordinal).ToList();
        if (categories.Count > MaxCategories || categories.Any(c => c.Length > Proposal.CategoryIdMaxLength))
            return Result<RouteResult>.Invalid(new ValidationError("categories", $"Name at most {MaxCategories} categories."));

        var all = RoutingRule.InTryOrder(await rules.ListAsync(new RoutingRulesSpec(), ct), kind).ToList();
        if (all.Count == 0) return new RouteResult(null, null, null);
        var tenant = await units.RequireUnitsAsync(log, ct);
        if (!tenant.IsSuccess) return tenant.As<RouteResult>();
        // A tag rule needs to know which units serve the categories; a unit rule does not.
        var keysOf = categories.Count > 0 && all.Any(r => r.UnitId is null) ? await terms.KeysAsync(ct) : null;
        return UnitRouting.Choose(all, tenant.Value, kind, categories, keysOf);
    }
}
