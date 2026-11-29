using Carter;
using Access = soft.square.net.WebApi.Modules.NewsRoom.Web.Access;
using Projects = soft.square.net.WebApi.Modules.NewsRoom.Web.Projects;
using Proposals = soft.square.net.WebApi.Modules.NewsRoom.Web.Proposals;
using Bindings = soft.square.net.WebApi.Modules.NewsRoom.Web.Bindings;
using PostWorkflows = soft.square.net.WebApi.Modules.NewsRoom.Web.PostWorkflows;
using Routing = soft.square.net.WebApi.Modules.NewsRoom.Web.Routing;
using RoutingRules = soft.square.net.WebApi.Modules.NewsRoom.Web.RoutingRules;
using Sections = soft.square.net.WebApi.Modules.NewsRoom.Web.Sections;
using Workload = soft.square.net.WebApi.Modules.NewsRoom.Web.Workload;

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
        Projects.Workflow.Map(projects);
        Projects.AskForWorkflow.Map(projects);
        Projects.ChooseWorkflow.Map(projects);

        var postWorkflows = app.MapGroup("/post-workflows").WithTags("Post workflows").AddEndpointFilter<NewsRoomProblemsFilter>();

        PostWorkflows.List.Map(postWorkflows);
        PostWorkflows.Choices.Map(postWorkflows);
        PostWorkflows.Create.Map(postWorkflows);
        PostWorkflows.Update.Map(postWorkflows);
        PostWorkflows.Delete.Map(postWorkflows);

        var bindings = app.MapGroup("/bindings").WithTags("Bindings").AddEndpointFilter<NewsRoomProblemsFilter>();

        Bindings.List.Map(bindings);
        Bindings.Resolve.Map(bindings);
        Bindings.Create.Map(bindings);
        Bindings.Update.Map(bindings);
        Bindings.Delete.Map(bindings);

        var rules = app.MapGroup("/routing-rules").WithTags("Routing").AddEndpointFilter<NewsRoomProblemsFilter>();

        RoutingRules.List.Map(rules);
        RoutingRules.Create.Map(rules);
        RoutingRules.Update.Map(rules);
        RoutingRules.Delete.Map(rules);

        var routing = app.MapGroup("/routing").WithTags("Routing").AddEndpointFilter<NewsRoomProblemsFilter>();

        Routing.Route.Map(routing);

        var sections = app.MapGroup("/sections").WithTags("Sections").AddEndpointFilter<NewsRoomProblemsFilter>();

        Sections.Suggestions.Map(sections);

        var workload = app.MapGroup("/workload").WithTags("Workload").AddEndpointFilter<NewsRoomProblemsFilter>();

        Workload.Query.Map(workload);
        Workload.GetByUnit.Map(workload);
        Workload.Reconcile.Map(workload);

        var access = app.MapGroup("/access").WithTags("Access").AddEndpointFilter<NewsRoomProblemsFilter>();

        Access.Mine.Map(access);
    }
}
