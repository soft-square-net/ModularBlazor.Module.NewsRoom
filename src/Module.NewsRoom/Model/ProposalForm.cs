using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.ModularBlazor.Abstractions.Lookups;

namespace soft.square.net.Module.NewsRoom.Model;

// The proposal form is the tenant's DynamicFields field proposal.default. These records are the part of
// GET /api/dynamicfields/fields/proposal.default/versions/0 the page draws; FormValues holds what is typed and turns it
// back into the content JSON, as DynamicFields' own editor does. Unlike that editor's dialog, the page can save an
// incomplete draft: NewsRoom checks the values only on submit.

public sealed record FormLookup(string Key, IReadOnlyList<string>? SearchFields = null, string? Mode = null, int? MinChars = null,
    string? ParentProperty = null, bool? Recursive = null, string? RootKey = null, int? MaxDepth = null, bool? LeafOnly = null,
    int? MaxSelections = null);

public sealed record FormProperty(string Key, string Label, string Kind, bool? Required = null, bool? Multiple = null,
    string? HelpText = null, int? MaxLength = null, decimal? Minimum = null, decimal? Maximum = null,
    IReadOnlyList<string>? Options = null, IReadOnlyList<string>? Accept = null, FormLookup? Lookup = null)
{
    public bool Is(string kind) => string.Equals(Kind, kind, StringComparison.OrdinalIgnoreCase);
}

public sealed record FormDefinition(string Key, int Version, string? Title, string? Description, IReadOnlyList<FormProperty> Properties)
{
    /// <summary>
    /// What the page draws when the tenant's form cannot be read (not published yet, or no dynamicfields.read): the title
    /// and the body, so a draft can still be written. Other values the proposal holds are kept as they are.
    /// </summary>
    public static FormDefinition Fallback(string titleLabel, string bodyLabel) => new(FormKey, 0, null, null,
    [
        new FormProperty("title", titleLabel, "Text", Required: true, MaxLength: 300),
        new FormProperty("body", bodyLabel, "RichText"),
    ]);

    public const string FormKey = "proposal.default";

    public bool IsFallback => Version == 0;
}

/// <summary>The proposal's values as the controls hold them.</summary>
public sealed class FormValues
{
    private readonly JsonObject _kept = [];

    public FormValues(FormDefinition form, JsonElement? content)
    {
        Form = form;
        var read = content is { ValueKind: JsonValueKind.Object } o ? o : (JsonElement?)null;
        Values = [.. form.Properties.Select(p => new FieldValue(p, Read(read, p.Key)))];

        // Only the fallback keeps what it does not draw: against the tenant's real form, a value it no longer has would
        // fail every submit with nothing on the page to remove.
        if (form.IsFallback && read is { } all)
            foreach (var property in all.EnumerateObject())
                if (form.Properties.All(p => p.Key != property.Name))
                    _kept[property.Name] = JsonNode.Parse(property.Value.GetRawText());
    }

    public FormDefinition Form { get; }
    public IReadOnlyList<FieldValue> Values { get; }

    /// <summary>The content object: every value that has something in it, in the form's order.</summary>
    public JsonObject ToJson()
    {
        var content = new JsonObject();
        foreach (var value in Values)
            if (value.ToJson() is { } json) content[value.Property.Key] = json;
        foreach (var (key, node) in _kept) content[key] = node?.DeepClone();
        return content;
    }

    public JsonElement ToElement() => JsonSerializer.SerializeToElement(ToJson());

    /// <summary>After a lookup value changes: empties the values that depend on it, all the way down.</summary>
    public void ClearDependents(FieldValue changed)
    {
        foreach (var dependent in Values.Where(v => v.Property.Lookup?.ParentProperty == changed.Property.Key && v != changed))
        {
            if (!dependent.HasValue) continue;
            dependent.Picks = [];
            dependent.Path = [];
            ClearDependents(dependent);
        }
    }

    /// <summary>The key a dependent lookup is filtered by: its parent's value, or null while that is empty.</summary>
    public string? ParentKey(FieldValue value) => value.Property.Lookup?.ParentProperty is { } parent
        ? Values.FirstOrDefault(v => v.Property.Key == parent)?.Picks.FirstOrDefault()?.Key
        : null;

    private static JsonElement? Read(JsonElement? obj, string key) =>
        obj is { } o && o.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    public sealed class FieldValue
    {
        public FieldValue(FormProperty property, JsonElement? value)
        {
            Property = property;
            if (IsLookup)
            {
                if (value is not { } v) return;
                if (Multiple)
                {
                    if (v.ValueKind == JsonValueKind.Array) Picks = [.. v.EnumerateArray().Select(ToItem).OfType<LookupItem>()];
                }
                else if (ToItem(v) is { } item)
                {
                    Picks = [item];
                    if (Recursive)
                        Path = [.. v.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.Array
                            ? path.EnumerateArray().Select(ToItem).OfType<LookupItem>() : [], item];
                }
            }
            else if (Multiple)
            {
                if (value is { ValueKind: JsonValueKind.Array } array) Items.AddRange(array.EnumerateArray().Select(ToText));
                if (!property.Is("Choice") && Items.Count == 0) Items.Add("");
            }
            else if (property.Is("Boolean"))
            {
                // Unset stays unset: an untouched checkbox adds no value.
                Flag = value is { ValueKind: JsonValueKind.True or JsonValueKind.False } b ? b.GetBoolean() : null;
            }
            else Text = value is { } one ? ToText(one) : "";
        }

        public FormProperty Property { get; }
        public bool Multiple => Property.Multiple == true;
        public bool IsLookup => Property.Is("Lookup") && Property.Lookup is not null;
        public bool Recursive => Property.Lookup?.Recursive == true;

        public string Text { get; set; } = "";
        public bool? Flag { get; set; }
        public List<string> Items { get; } = [];

        /// <summary>A lookup's value or values.</summary>
        public IReadOnlyList<LookupItem> Picks { get; set; } = [];

        /// <summary>A recursive lookup's path from the root; its last item is the value.</summary>
        public IReadOnlyList<LookupItem> Path { get; set; } = [];

        public bool HasValue => IsLookup ? (Recursive && !Multiple ? Path.Count > 0 : Picks.Count > 0)
            : Multiple ? Items.Any(i => i.Trim().Length > 0)
            : Property.Is("Boolean") ? Flag is not null : Text.Trim().Length > 0;

        public JsonNode? ToJson()
        {
            if (!HasValue) return null;
            if (IsLookup)
            {
                if (Multiple) return new JsonArray([.. Picks.Select(Node)]);
                if (!Recursive) return Node(Picks[0]);
                var leaf = Node(Path[^1]);
                if (Path.Count > 1) leaf["path"] = new JsonArray([.. Path.Take(Path.Count - 1).Select(Node)]);
                return leaf;
            }
            if (Multiple) return new JsonArray([.. Items.Where(i => i.Trim().Length > 0).Select(Typed)]);
            return Property.Is("Boolean") ? JsonValue.Create(Flag!.Value) : Typed(Text);
        }

        /// <summary>Typed where it parses; otherwise as typed, so the server's check reports it at its path.</summary>
        private JsonNode? Typed(string text)
        {
            var t = Property.Is("RichText") ? text : text.Trim();
            if (Property.Is("Integer") && long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                return JsonValue.Create(n);
            if (Property.Is("Decimal") && decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var d))
                return JsonValue.Create(d);
            // datetime-local has no offset: the browser's own applies.
            if (Property.Is("DateTime") && DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local))
                return JsonValue.Create(new DateTimeOffset(local).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture));
            return JsonValue.Create(t);
        }

        private static JsonNode Node(LookupItem item) => new JsonObject { ["key"] = item.Key, ["text"] = item.Text };

        private static LookupItem? ToItem(JsonElement v) =>
            v.ValueKind == JsonValueKind.Object && v.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String
                ? new LookupItem(key.GetString()!,
                    v.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString()! : key.GetString()!)
                : null;

        private string ToText(JsonElement v) => v.ValueKind switch
        {
            JsonValueKind.String when Property.Is("DateTime")
                && DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) =>
                at.ToLocalTime().ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            JsonValueKind.String => v.GetString() ?? "",
            _ => v.GetRawText()
        };
    }
}
