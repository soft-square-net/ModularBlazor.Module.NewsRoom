using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

/// <summary>What a moderator chose for one post, checked. <see cref="PressId"/> is that of its categories.</summary>
public sealed record ProjectChoice(string PostKind, Guid SectionId, string SectionPath, IReadOnlyList<string> Categories,
    string PressId);

/// <summary>
/// Checks a moderator's choices before anything is saved, so a project is not made that Content or the workflow could never
/// carry out: the kind is a published root post field (DynamicFields), the unit a Section of the tenant (Organization) and
/// the categories exist in one press (Content). A Content category id is a Taxonomies term id, and one term can be a
/// category of several presses: the press is the one given, else the only press that has every category, else (a
/// correction) the project's own press when it has them all; otherwise the line has to say which. Whether the Section serves the categories is the workflow's check, which
/// leads to NeedsModeration, not to a refusal here.
/// <para>The answers are cached for the request, so ten lines ask each service once.</para>
/// </summary>
public sealed class ProjectChoices(IPostKinds kinds, IContentPosts content, IUnitLookup units, IOptions<NewsRoomOptions> options,
    ILogger<ProjectChoices> log)
{
    private IReadOnlyList<PostKindInfo>? _kinds;
    private Dictionary<string, HashSet<string>>? _presses;
    private readonly Dictionary<(string Press, Guid Section), TimeSpan> _times = [];
    private readonly Dictionary<Guid, UnitInfo?> _units = [];

    /// <summary>
    /// 400 naming the field (<c>{at}.postKind</c>, <c>{at}.sectionId</c>, <c>{at}.categories</c>, <c>{at}.pressId</c>) for
    /// a bad choice, 503 when a service cannot answer.
    /// </summary>
    /// <param name="pressId">The press the categories are of; null: found from them (see the class).</param>
    /// <param name="preferredPress">A correction's current press: taken when the categories are in it and in others too.</param>
    public async Task<Result<ProjectChoice>> CheckAsync(string? postKind, Guid sectionId, IReadOnlyList<string>? categories, string at,
        CancellationToken ct, string? pressId = null, string? preferredPress = null)
    {
        var kind = postKind?.Trim() ?? "";
        var wanted = (categories ?? []).Select(c => c?.Trim() ?? "").Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (kind.Length == 0) return Bad($"{at}.postKind", "Choose the post kind.");
        if (sectionId == Guid.Empty) return Bad($"{at}.sectionId", "Choose the Section.");
        if (wanted.Count == 0) return Bad($"{at}.categories", "A post needs at least one category.");
        if (wanted.Count > Proposal.MaxCategories) return Bad($"{at}.categories", $"A post is in at most {Proposal.MaxCategories} categories.");

        try
        {
            _kinds ??= await kinds.ListAsync(ct);
            if (_kinds.All(k => k.Key != kind))
                return Bad($"{at}.postKind", $"'{kind}' is not a published DynamicFields root post field.");

            if (!_units.TryGetValue(sectionId, out var unit)) _units[sectionId] = unit = await units.FindAsync(sectionId, ct);
            if (unit is null) return Bad($"{at}.sectionId", $"The tenant has no Organization unit {UnitPaths.Id(sectionId)}.");
            var type = options.Value.SectionTypeKey;
            if (type.Length > 0 && !string.Equals(unit.TypeKey, type, StringComparison.OrdinalIgnoreCase))
                return Bad($"{at}.sectionId", $"The unit {UnitPaths.Id(sectionId)} is not a Section (its type is '{unit.TypeKey}').");

            _presses ??= (await content.CategoriesAsync(ct))
                .GroupBy(c => c.Id, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(c => c.PressId).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
            var unknown = wanted.Where(c => !_presses.ContainsKey(c)).ToList();
            if (unknown.Count > 0) return Bad($"{at}.categories", $"Content has no category {string.Join(", ", unknown.Select(c => $"'{c}'"))}.");

            var press = PressOf(wanted, pressId?.Trim(), preferredPress, _presses, out var problem);
            if (press is null) return Bad(problem!.Value.Field.Length == 0 ? $"{at}.categories" : $"{at}.{problem.Value.Field}", problem.Value.Message);
            return new ProjectChoice(kind, unit.Id, unit.Path, wanted, press);
        }
        catch (Exception e) when (e is PostKindsUnavailableException or UnitLookupUnavailableException or ContentUnavailableException
                                      or ContentRefusedException)
        {
            log.LogWarning(e, "A moderator's choice could not be checked: {Reason}", e.Message);
            return Result<ProjectChoice>.Unavailable($"The choice could not be checked ({e.Message}); try again later.");
        }
    }

    /// <summary>How long a post of this choice gets, from approval: Content's processing time. 503 when it cannot say.</summary>
    public async Task<Result<TimeSpan>> ProcessingTimeAsync(ProjectChoice choice, CancellationToken ct)
    {
        var key = (choice.PressId, choice.SectionId);
        if (_times.TryGetValue(key, out var known)) return known;
        try
        {
            var minutes = await content.ProcessingMinutesAsync(choice.PressId, choice.SectionId, ct);
            if (minutes <= 0) throw new ContentUnavailableException("Content's processing time is not a length of time");
            return _times[key] = TimeSpan.FromMinutes(minutes);
        }
        catch (Exception e) when (e is ContentUnavailableException or ContentRefusedException)
        {
            log.LogWarning(e, "The processing time of press {Press} could not be read: {Reason}", choice.PressId, e.Message);
            return Result<TimeSpan>.Unavailable($"Content did not say how long the post gets ({e.Message}); try again later.");
        }
    }

    /// <summary>The press of the categories (see the class), or null and why.</summary>
    public static string? PressOf(IReadOnlyList<string> categories, string? pressId, string? preferredPress,
        IReadOnlyDictionary<string, HashSet<string>> presses, out (string Field, string Message)? problem)
    {
        problem = null;
        if (!string.IsNullOrEmpty(pressId))
        {
            var missing = categories.Where(c => !presses[c].Contains(pressId)).ToList();
            if (missing.Count == 0) return pressId;
            problem = ("pressId", $"Press '{pressId}' has no category {string.Join(", ", missing.Select(c => $"'{c}'"))}.");
            return null;
        }
        var common = new HashSet<string>(presses[categories[0]], StringComparer.Ordinal);
        foreach (var category in categories.Skip(1)) common.IntersectWith(presses[category]);
        if (common.Count == 1) return common.First();
        if (common.Count == 0)
        {
            problem = ("", "A post's categories are all of one press.");
            return null;
        }
        if (preferredPress is not null && common.Contains(preferredPress)) return preferredPress;
        problem = ("pressId", $"The categories are in several presses ({string.Join(", ", common.Order(StringComparer.Ordinal))}): say which press (pressId).");
        return null;
    }

    private static Result<ProjectChoice> Bad(string field, string message) =>
        Result<ProjectChoice>.Invalid(new ValidationError(field, message));
}
