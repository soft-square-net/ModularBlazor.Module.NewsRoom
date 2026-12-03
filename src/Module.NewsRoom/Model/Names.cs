namespace soft.square.net.Module.NewsRoom.Model;

// What the pages read from the other modules to show names instead of ids. Only the members used are declared, so the
// module needs none of their client packages.

/// <summary>A unit of Organization's local directory.</summary>
public sealed record UnitEntry(Guid Id, Guid? ParentId, string TypeKey, string Path, string NameEn, string NameAr,
    IReadOnlyList<string>? Tags = null, IReadOnlyList<string>? Categories = null, bool InTenant = true);

/// <summary>A Content category.</summary>
public sealed record CategoryEntry(string Id, string PressId, string? Name, string? NameEn, string? NameAr);

/// <summary>A Content press.</summary>
public sealed record PressEntry(string Id, string? Name);

/// <summary>A post kind: a published DynamicFields root post field.</summary>
public sealed record KindEntry(string Key, string? Title);

/// <summary>A member of a unit, as Organization lists them. <see cref="Subject"/> is the user id in access tokens.</summary>
public sealed record MemberEntry(string Subject, string? DisplayName);

/// <summary>
/// Names for ids, in the UI language. Whatever cannot be named (the list was not readable, or the id is not on it) shows a
/// short form of the id, never nothing.
/// </summary>
public sealed class Names(string language)
{
    private readonly Dictionary<Guid, UnitEntry> _units = [];
    private readonly Dictionary<string, CategoryEntry> _categories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _kinds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _people = new(StringComparer.Ordinal);

    public bool Arabic { get; } = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<UnitEntry> Units { get; private set; } = [];
    public IReadOnlyList<CategoryEntry> Categories { get; private set; } = [];
    public IReadOnlyList<PressEntry> Presses { get; private set; } = [];
    public IReadOnlyList<KindEntry> Kinds { get; private set; } = [];

    public void SetUnits(IEnumerable<UnitEntry> units)
    {
        Units = [.. units.OrderBy(u => u.Path, StringComparer.Ordinal)];
        _units.Clear();
        foreach (var unit in Units) _units[unit.Id] = unit;
    }

    public void SetCategories(IEnumerable<CategoryEntry> categories, IEnumerable<PressEntry> presses)
    {
        Categories = [.. categories];
        Presses = [.. presses];
        _categories.Clear();
        foreach (var category in Categories) _categories[category.Id] = category;
    }

    public void SetKinds(IEnumerable<KindEntry> kinds)
    {
        Kinds = [.. kinds.OrderBy(k => k.Key, StringComparer.Ordinal)];
        _kinds.Clear();
        foreach (var kind in Kinds)
            if (!string.IsNullOrWhiteSpace(kind.Title)) _kinds[kind.Key] = kind.Title;
    }

    public void AddPeople(IEnumerable<MemberEntry> members)
    {
        foreach (var member in members)
            if (!string.IsNullOrWhiteSpace(member.Subject) && !string.IsNullOrWhiteSpace(member.DisplayName))
                _people[member.Subject] = member.DisplayName;
    }

    public static string Short(string id) => id.Length <= 8 ? id : id[..8];

    public bool KnowsUnit(Guid id) => _units.ContainsKey(id);

    public string Unit(Guid id) =>
        _units.TryGetValue(id, out var unit) ? Pick(unit.NameEn, unit.NameAr) ?? Short(id.ToString("N")) : Short(id.ToString("N"));

    /// <summary>A unit with its parents ("News / Politics"), for pickers where two units may share a name.</summary>
    public string UnitPathName(Guid id)
    {
        if (!_units.TryGetValue(id, out var unit)) return Unit(id);
        var parts = unit.Path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Guid.TryParse(p, out var part) && _units.ContainsKey(part) ? Unit(part) : null)
            .OfType<string>().ToList();
        return parts.Count == 0 ? Unit(id) : string.Join(" / ", parts);
    }

    public string Category(string id) =>
        _categories.TryGetValue(id, out var c) ? Pick(c.NameEn, c.NameAr) ?? c.Name ?? id : id;

    public string CategoryList(IEnumerable<string> ids) => string.Join(Arabic ? "، " : ", ", ids.Select(Category));

    public string? PressOf(string categoryId) => _categories.GetValueOrDefault(categoryId)?.PressId;

    public string Press(string id) => Presses.FirstOrDefault(p => p.Id == id)?.Name is { Length: > 0 } name ? name : id;

    public string Kind(string key) => _kinds.GetValueOrDefault(key) ?? key;

    /// <summary>A name given in English and, maybe, in Arabic, in the UI language.</summary>
    public string Localized(string english, string? arabic) => Pick(english, arabic) ?? english;

    public string Person(string? userId) =>
        string.IsNullOrEmpty(userId) ? "" : _people.GetValueOrDefault(userId) ?? Short(userId);

    /// <summary>Whether the person has a name here; when not, the page puts the full id in a tooltip.</summary>
    public bool Knows(string userId) => _people.ContainsKey(userId);

    private string? Pick(string? english, string? arabic)
    {
        var (first, second) = Arabic ? (arabic, english) : (english, arabic);
        return !string.IsNullOrWhiteSpace(first) ? first : !string.IsNullOrWhiteSpace(second) ? second : null;
    }
}
