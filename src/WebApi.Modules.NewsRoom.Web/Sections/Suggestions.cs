using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Routing;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Sections;

/// <summary>
/// GET /sections/suggestions: the Sections that serve some of the categories, best first. With <c>sectionId</c>, that
/// Section is listed too, even when it serves none, so a client can say whether a workflow is bound there.
/// </summary>
public sealed class Suggestions : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/suggestions", HandleAsync)
            .RequirePermission(NewsRoomPermissions.Moderate)
            .WithName("NewsRoom_SuggestSections")
            .WithSummary("The Sections that serve some of the categories.");

    private static async Task<Results<Ok<IReadOnlyList<SectionSuggestion>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string[]? categories = null, string? postKind = null, Guid? sectionId = null) =>
        (await sender.Send(new SuggestSectionsQuery(categories, postKind, sectionId), ct)).ToOkResult();
}
