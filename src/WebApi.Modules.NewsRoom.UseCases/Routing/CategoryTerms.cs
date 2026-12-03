using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Posts;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

/// <summary>
/// What a Section's categories may name to serve a Content category: the category's id, or the id of the Taxonomies term
/// it points to (Organization's Sections list terms; a category of old, with no term, only by its id).
/// </summary>
public sealed class CategoryTerms(IContentPosts content, ILogger<CategoryTerms> log)
{
    /// <summary>
    /// The keys of each category (its id first, then its term id as text). When Content cannot be read, each category is
    /// known by its id only: Sections that list it by id still match.
    /// </summary>
    public async Task<Func<string, IReadOnlyList<string>>> KeysAsync(CancellationToken ct)
    {
        Dictionary<string, int?> terms;
        try
        {
            terms = (await content.CategoriesAsync(ct)).GroupBy(c => c.Id, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().TermId, StringComparer.Ordinal);
        }
        catch (Exception e) when (e is ContentUnavailableException or ContentRefusedException)
        {
            log.LogWarning(e, "Content's categories could not be read; Sections are matched by category ids only: {Reason}", e.Message);
            terms = [];
        }
        return id => Of(id, terms.GetValueOrDefault(id));
    }

    /// <summary>A category's keys: its id, and its term id as text when it has one.</summary>
    public static IReadOnlyList<string> Of(string id, int? termId) =>
        termId is { } term ? [id, term.ToString(System.Globalization.CultureInfo.InvariantCulture)] : [id];

    /// <summary>Each category by its id only (no term known).</summary>
    public static IReadOnlyList<string> IdOnly(string id) => [id];
}
