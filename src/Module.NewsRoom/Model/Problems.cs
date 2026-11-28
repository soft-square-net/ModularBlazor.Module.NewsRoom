using System.Text.Json;

namespace soft.square.net.Module.NewsRoom.Model;

/// <summary>One of DynamicFields' problems with a proposal's values: a JSON path ("/content/title") and what is wrong.</summary>
public sealed record FieldProblem(string Path, string Message);

/// <summary>What a problem-details body said: its explanation and, for a 422, the problems by value.</summary>
public sealed record ApiProblem(string? Detail, IReadOnlyList<FieldProblem> Problems)
{
    public static ApiProblem None { get; } = new(null, []);

    /// <summary>Reads a problem-details body; anything else is <see cref="None"/>.</summary>
    public static ApiProblem Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.TrimStart().StartsWith('{')) return None;
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            return new ApiProblem(Text(root, "detail") ?? Text(root, "title"),
                root.TryGetProperty("problems", out var problems) ? Read(problems) : []);
        }
        catch (JsonException)
        {
            return None;
        }
    }

    /// <summary>The <c>problems</c> extension of a problem-details response.</summary>
    public static IReadOnlyList<FieldProblem> Read(JsonElement problems) =>
        problems.ValueKind != JsonValueKind.Array ? [] :
        [
            .. problems.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object)
                .Select(p => new FieldProblem(Text(p, "path") ?? "", Text(p, "message") ?? ""))
        ];

    /// <summary>The value a problem is about ("/content/topics/1" → "topics"), or null.</summary>
    public static string? KeyOf(FieldProblem problem)
    {
        var parts = problem.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0] == "content" ? parts[1].Replace("~1", "/").Replace("~0", "~") : null;
    }

    private static string? Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text : null;
}
