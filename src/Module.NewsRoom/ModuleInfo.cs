using soft.square.net.ModularBlazor.Abstractions;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// Open to every signed-in user: what each one may do is decided by the API (newsroom.* permissions in the user's
// tenant), and the page shows its answer. The API is tenant-bound, so sign in to a tenant to use it.
[assembly: ClientModule(Name = "NewsRoom", Layout = "default", RoutePrefixes = new[] { "newsroom" },
    Dependencies = new[] { "WebApi.Modules.NewsRoom.Client" }, Styles = new[] { "newsroom.css" },
    NavTitle = "NewsRoom", NavHref = "newsroom", NavOrder = 50)]

// The menu (it replaces the NavTitle entry): one group with a link per page.
[assembly: MenuGroup("newsroom", "NewsRoom", Icon = "newspaper", Order = 50)]
// "newsroom/proposals", not "newsroom": the menu marks a link by prefix, so "newsroom" would be marked on every page.
[assembly: MenuLink("proposals", "My proposals", "newsroom/proposals", Parent = "newsroom", Icon = "lightbulb", Order = 10)]
[assembly: MenuLink("queue", "Moderation queue", "newsroom/queue", Parent = "newsroom", Icon = "rule", Order = 20,
    Permissions = new[] { "newsroom.moderate" })]
[assembly: MenuLink("projects", "Post projects", "newsroom/projects", Parent = "newsroom", Icon = "article", Order = 30,
    Permissions = new[] { "newsroom.moderate", "newsroom.projects", "newsroom.workflow", "newsroom.propose" })]
[assembly: MenuLink("bindings", "Workflow bindings", "newsroom/admin/bindings", Parent = "newsroom", Icon = "account_tree", Order = 40,
    Permissions = new[] { "newsroom.manage" })]
[assembly: MenuLink("routing", "Routing rules", "newsroom/admin/routing", Parent = "newsroom", Icon = "alt_route", Order = 50,
    Permissions = new[] { "newsroom.manage" })]
[assembly: MenuLink("workload", "Workload", "newsroom/admin/workload", Parent = "newsroom", Icon = "groups", Order = 60,
    Permissions = new[] { "newsroom.manage", "newsroom.moderate", "newsroom.workflow" })]
