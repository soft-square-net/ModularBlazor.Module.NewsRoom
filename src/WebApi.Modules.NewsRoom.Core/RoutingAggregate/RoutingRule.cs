namespace soft.square.net.WebApi.Modules.NewsRoom.Core.RoutingAggregate;

/// <summary>
/// Which unit makes a content kind: a specific unit, or a unit carrying a tag. Rules of the exact kind are tried before
/// those of <see cref="AnyKind"/>, each group in <see cref="Order"/>.
/// </summary>
public sealed class RoutingRule : AggregateRoot<int>, ITenantOwned
{
    public const string AnyKind = "*";
    public const int KindMaxLength = 100;
    public const int TagMaxLength = 100;
    public const int UserIdMaxLength = 200;

    private RoutingRule() { } // EF Core

    public string TenantId { get; set; } = "";

    public string ContentKind { get; private set; } = "";

    /// <summary>The unit the work goes to; null when the rule names a tag.</summary>
    public Guid? UnitId { get; private set; }

    /// <summary>The tag of the unit the work goes to; null when the rule names a unit.</summary>
    public string? UnitTag { get; private set; }

    public int Order { get; private set; }

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Bumped by every change; a concurrency token.</summary>
    public int Version { get; private set; }

    public static RoutingRule Create(string contentKind, Guid? unitId, string? unitTag, int order, string by, DateTimeOffset now)
    {
        var rule = new RoutingRule();
        rule.Set(contentKind, unitId, unitTag, order, by, now);
        return rule;
    }

    public void Set(string contentKind, Guid? unitId, string? unitTag, int order, string by, DateTimeOffset now)
    {
        var kind = contentKind?.Trim() ?? "";
        if (kind.Length is 0 or > KindMaxLength) throw new DomainException($"A rule names a content kind, or \"{AnyKind}\".");
        var tag = string.IsNullOrWhiteSpace(unitTag) ? null : unitTag.Trim();
        var unit = unitId == Guid.Empty ? null : unitId;
        if (unit is null == tag is null) throw new DomainException("A rule names a unit or a unit tag, and not both.");
        if (tag?.Length > TagMaxLength) throw new DomainException($"A tag is at most {TagMaxLength} characters.");
        ContentKind = kind;
        UnitId = unit;
        UnitTag = tag;
        Order = order;
        UpdatedBy = by;
        UpdatedAt = now;
        Version++;
    }

    /// <summary>The same kind going to the same target: a second such rule would never matter.</summary>
    public bool SameAs(string contentKind, Guid? unitId, string? unitTag) =>
        ContentKind == contentKind.Trim() && UnitId == (unitId == Guid.Empty ? null : unitId)
        && string.Equals(UnitTag, string.IsNullOrWhiteSpace(unitTag) ? null : unitTag.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The rules for a content kind, in the order they are tried.</summary>
    public static IEnumerable<RoutingRule> InTryOrder(IEnumerable<RoutingRule> rules, string contentKind)
    {
        var all = rules.ToList();
        return Sorted(all.Where(r => r.ContentKind == contentKind && contentKind != AnyKind))
            .Concat(Sorted(all.Where(r => r.ContentKind == AnyKind)));
    }

    private static IEnumerable<RoutingRule> Sorted(IEnumerable<RoutingRule> rules) => rules.OrderBy(r => r.Order).ThenBy(r => r.Id);
}

/// <summary>One rule, tracked.</summary>
public sealed class RoutingRuleByIdSpec : SingleResultSpecification<RoutingRule>
{
    public RoutingRuleByIdSpec(int id) => Query.Where(r => r.Id == id);
}

/// <summary>Every rule of the tenant (there are few), untracked.</summary>
public sealed class RoutingRulesSpec : Specification<RoutingRule>
{
    public RoutingRulesSpec() => Query.OrderBy(r => r.ContentKind).ThenBy(r => r.Order).ThenBy(r => r.Id).AsNoTracking();
}
