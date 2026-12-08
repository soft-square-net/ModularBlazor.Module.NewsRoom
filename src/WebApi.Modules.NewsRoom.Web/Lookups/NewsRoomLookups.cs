using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web.Lookups;

/// <summary>
/// The module's lookups (<c>/api/newsroom/lookups/{name}</c>):
/// <list type="bullet">
/// <item><c>newsroom.projects</c>: the post projects the caller may see, newest first, the same ones
/// <c>GET /projects</c> lists (<see cref="ProjectAccess.VisibilityAsync"/>). Key = the project id, text = the working
/// title (the proposal's title, in the language it was written in: a project has no translations). Filters:
/// <c>State</c> (picked from <c>newsroom.project-states</c>), <c>ProposalUnitId</c> and <c>SectionId</c> (picked from
/// <c>organization.units</c>), <c>PostKind</c> (picked from <c>dynamicfields.post-kinds</c>). Needs
/// <see cref="NewsRoomPermissions.Projects"/> in some scope; the rows are then narrowed to the caller's units.</item>
/// <item><c>newsroom.project-states</c>: the fixed list of project states, in Arabic and English. Not personal, so it
/// needs no permission.</item>
/// </list>
/// Projects are never deleted (a killed one keeps its row), so every key keeps resolving.
/// </summary>
public sealed class NewsRoomLookups : ILookupModule
{
    public const string Projects = "projects";
    public const string ProjectStates = "project-states";

    public const string Prefix = "newsroom.";
    public const string UnitsLookup = "organization.units";
    public const string PostKindsLookup = "dynamicfields.post-kinds";

    public void Register(ILookupBuilder lookups)
    {
        lookups.For<PostProject>(Projects)
            .Label("Post projects", "The post projects you may follow, by working title, newest first.")
            .Permission(NewsRoomPermissions.Projects)
            .Source(ProjectLookupSource.Query)
            .Key(p => p.Id)
            .Text(p => p.Title)
            .SearchOn(nameof(PostProject.Title), nameof(PostProject.PostPublicId))
            .OrderBy(p => p.CreatedAt, descending: true)
            .FilterOn(nameof(PostProject.State), "State", Prefix + ProjectStates)
            .FilterOn(nameof(PostProject.ProposalUnitId), "Unit", UnitsLookup)
            .FilterOn(nameof(PostProject.SectionId), "Section", UnitsLookup)
            .FilterOn(nameof(PostProject.PostKind), "Kind", PostKindsLookup)
            .Columns(nameof(PostProject.State), nameof(PostProject.PostKind), nameof(PostProject.SectionId),
                nameof(PostProject.ProposalUnitId), nameof(PostProject.PostPublicId));

        lookups.For<ProjectStateRow>(ProjectStates)
            .Label("Project states", "The states of a post project, from approval to publication.")
            .Source(_ => ProjectStateRow.All.AsQueryable())
            .Key(s => s.State)
            .Text(s => s.Name)
            .Text("ar", s => s.NameAr)
            .SearchOn(nameof(ProjectStateRow.Name), nameof(ProjectStateRow.NameAr))
            .OrderBy(s => s.Order);
    }
}

/// <summary>Where <c>newsroom.projects</c> reads from: the tenant's projects the caller may see.</summary>
public static class ProjectLookupSource
{
    public static IQueryable<PostProject> Query(IServiceProvider services)
    {
        var projects = services.GetRequiredService<NewsRoomDbContext>().Projects.AsNoTracking();
        var access = services.GetRequiredService<ProjectAccess>();
        if (access.UserId is null) return projects.Where(_ => false);
        // A lookup source is synchronous; the scopes are the request's (as Organization's lookups read them).
        var visible = access.VisibilityAsync(CancellationToken.None).GetAwaiter().GetResult();
        return visible is null ? projects : projects.Where(ProjectListSpec.VisibleTo(visible));
    }
}

/// <summary>One row of <c>newsroom.project-states</c>: a <see cref="ProjectState"/> with its English and Arabic name.</summary>
public sealed class ProjectStateRow
{
    public ProjectState State { get; init; }
    public string Name { get; init; } = "";
    public string NameAr { get; init; } = "";
    public int Order { get; init; }

    /// <summary>In the order a project moves through them; the names are the app's (<c>i18n/ar.json</c>).</summary>
    public static IReadOnlyList<ProjectStateRow> All { get; } =
    [
        new() { State = ProjectState.Approved, Name = "Approved", NameAr = "مقبول", Order = 0 },
        new() { State = ProjectState.InProduction, Name = "In production", NameAr = "قيد الإنتاج", Order = 1 },
        new() { State = ProjectState.NeedsModeration, Name = "Needs moderation", NameAr = "يحتاج إلى مراجعة المشرف", Order = 2 },
        new() { State = ProjectState.ReadyForDesk, Name = "Ready for desk", NameAr = "جاهز لمكتب التحرير", Order = 3 },
        new() { State = ProjectState.Scheduled, Name = "Scheduled", NameAr = "مجدول", Order = 4 },
        new() { State = ProjectState.Published, Name = "Published", NameAr = "منشور", Order = 5 },
        new() { State = ProjectState.Killed, Name = "Killed", NameAr = "مُلغى نهائياً", Order = 6 },
    ];
}
