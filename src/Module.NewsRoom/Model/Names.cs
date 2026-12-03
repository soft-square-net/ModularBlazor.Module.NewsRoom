namespace soft.square.net.Module.NewsRoom.Model;

// What the pages read from the other modules to show names instead of ids. Only the members used are declared, so the
// module needs none of their client packages.

/// <summary>A unit of Organization's local directory.</summary>
public sealed record UnitEntry(Guid Id, Guid? ParentId, string TypeKey, string Path, string NameEn, string NameAr,
    IReadOnlyList<string>? Tags = null, IReadOnlyList<string>? Categories = null, bool InTenant = true);

/// <summary>
/// A Content category of a press. Its id is a Taxonomies term id, and one term can be a category of several presses, so a
/// category is known by its press and id together.
/// </summary>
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
    private readonly Dictionary<(string Press, string Id), CategoryEntry> _categories = [];
    private readonly Dictionary<string, List<string>> _pressesOf = new(StringComparer.Ordinal);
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
        _pressesOf.Clear();
        foreach (var category in Categories)
        {
            if (!_categories.TryAdd((category.PressId, category.Id), category)) continue;
            if (!_pressesOf.TryGetValue(category.Id, out var having)) _pressesOf[category.Id] = having = [];
            having.Add(category.PressId);
        }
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

    /// <summary>A category's name: as a category of <paramref name="press"/> when given, else of the first press that has it.</summary>
    public string Category(string id, string? press = null) =>
        Entry(id, press) is { } c ? Pick(c.NameEn, c.NameAr) ?? c.Name ?? id : id;

    public string CategoryList(IEnumerable<string> ids, string? press = null) =>
        string.Join(Arabic ? "، " : ", ", ids.Select(id => Category(id, press)));

    /// <summary>The presses that have a category with this id (a term can be a category of several).</summary>
    public IReadOnlyList<string> PressesOf(string categoryId) => _pressesOf.GetValueOrDefault(categoryId) ?? [];

    /// <summary>Some press has a category with this id.</summary>
    public bool KnowsCategory(string id) => _pressesOf.ContainsKey(id);

    public bool HasCategory(string press, string id) => _categories.ContainsKey((press, id));

    /// <summary>The one press that has all these categories; null when none or several do (or none is given).</summary>
    public string? CommonPress(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0) return null;
        var common = PressesOf(ids[0]).ToList();
        foreach (var id in ids.Skip(1)) common.RemoveAll(p => !HasCategory(p, id));
        return common.Count == 1 ? common[0] : null;
    }

    private CategoryEntry? Entry(string id, string? press) =>
        press is not null && _categories.TryGetValue((press, id), out var own) ? own
        : _pressesOf.TryGetValue(id, out var presses) ? _categories[(presses[0], id)] : null;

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
