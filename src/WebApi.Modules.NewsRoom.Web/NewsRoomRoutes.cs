using Carter;
using Projects = soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;
using Proposals = soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;

namespace soft.square.net.WebApi.Modules.NewsRoom.Web;

/// <summary>
/// The module's route table, and its only Carter module (the runtime maps the Carter modules of the entry assembly,
/// under <c>/api/newsroom</c>). Every endpoint is listed here once, in the order of the OpenAPI document. A new
/// endpoint: add its file under the resource folder, then one line here.
/// </summary>
public sealed class NewsRoomRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Problem details for domain rules and lost races, on the module's own group (module code, unloads with it).
        var proposals = app.MapGroup("/proposals").WithTags("Proposals").AddEndpointFilter<NewsRoomProblemsFilter>();

        Proposals.ListMine.Map(proposals);
        Proposals.ListQueue.Map(proposals);
        Proposals.GetById.Map(proposals);
        Proposals.Create.Map(proposals);
        Proposals.Edit.Map(proposals);
        Proposals.Delete.Map(proposals);
        Proposals.Submit.Map(proposals);
        Proposals.Return.Map(proposals);
        Proposals.Cancel.Map(proposals);
        Proposals.Approve.Map(proposals);

        var projects = app.MapGroup("/projects").WithTags("Projects").AddEndpointFilter<NewsRoomProblemsFilter>();

        Projects.List.Map(projects);
        Projects.GetById.Map(projects);
        Projects.GetProposal.Map(projects);
        Projects.ReportState.Map(projects);
        Projects.Fix.Map(projects);
        Projects.Kill.Map(projects);
        Projects.Draft.Map(projects);
    }
}
