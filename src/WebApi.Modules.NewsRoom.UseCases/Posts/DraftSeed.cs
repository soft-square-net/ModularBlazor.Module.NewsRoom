using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

/// <summary>
/// The draft post of a project, seeded from its proposal: the title as the root's <c>headline</c>, and the proposal's
/// <c>image</c> and <c>body</c> where the kind has a value of the same key and type. DynamicFields refuses values a field
/// does not define, so nothing else is copied. A body the root cannot hold goes to Content's plain body text, without its
/// HTML (DynamicFields' rich text is HTML); the proposal keeps the formatted one.
/// <para>Nothing is checked or cut here: Content and DynamicFields check the post before it can be published.</para>
/// </summary>
public static partial class DraftSeed
{
    public const string Headline = "headline";
    public const string Image = "image";
    public const string Body = "body";

    public static NewDraft Of(PostProject project, PostKindInfo kind, IReadOnlyDictionary<string, string> kindValues,
        string proposalValuesJson)
    {
        using var proposal = JsonDocument.Parse(proposalValuesJson);
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (Is(kindValues, Headline, "Text")) values[Headline] = JsonSerializer.SerializeToElement(project.Title);
        if (Is(kindValues, Image, "Asset") && Value(proposal, Image) is { } image) values[Image] = image;

        var plain = "";
        if (Value(proposal, Body) is { } body)
        {
            var text = body.ValueKind == JsonValueKind.String ? body.GetString()! : null;
            if (text is not null && Is(kindValues, Body, "RichText")) values[Body] = body;
            else plain = PlainText(text ?? "");
        }
        return new NewDraft(project.PostKind, kind.Version, project.Title, plain, JsonSerializer.SerializeToElement(values),
            project.Categories, project.PressId);
    }

    /// <summary>HTML as text: blocks and line breaks become new lines. Text without tags stays as it is.</summary>
    private static string PlainText(string text)
    {
        if (!Tag().IsMatch(text)) return text;
        var lines = WebUtility.HtmlDecode(Tag().Replace(BlockEnd().Replace(text, "\n"), ""));
        return BlankLines().Replace(lines, "\n\n").Trim();
    }

    [GeneratedRegex(@"</?[a-zA-Z][^<>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"<br\s*/?>|</(?:p|div|li|h[1-6]|blockquote|pre|tr)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnd();

    [GeneratedRegex(@"\n\s*\n\s*")]
    private static partial Regex BlankLines();

    private static bool Is(IReadOnlyDictionary<string, string> values, string key, string type) =>
        values.TryGetValue(key, out var found) && string.Equals(found, type, StringComparison.OrdinalIgnoreCase);

    private static JsonElement? Value(JsonDocument proposal, string key) =>
        proposal.RootElement.TryGetProperty(key, out var value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? value.Clone()
            : null;
}
