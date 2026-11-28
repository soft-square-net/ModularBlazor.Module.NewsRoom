using soft.square.net.ModularBlazor.Abstractions;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// Open to every signed-in user: what each one may do is decided by the API (newsroom.* permissions in the user's
// tenant), and the page shows its answer. The API is tenant-bound, so sign in to a tenant to use it.
[assembly: ClientModule(Name = "NewsRoom", Layout = "default", RoutePrefixes = new[] { "newsroom" },
    Dependencies = new[] { "WebApi.Modules.NewsRoom.Client" }, Styles = new[] { "newsroom.css" },
    NavTitle = "NewsRoom", NavHref = "newsroom", NavOrder = 50)]

// The menu (it replaces the NavTitle entry): one group with a link per page.
[assembly: MenuGroup("newsroom", "NewsRoom", Icon = "newspaper", Order = 50)]
[assembly: MenuLink("proposals", "My proposals", "newsroom", Parent = "newsroom", Icon = "lightbulb", Order = 10)]
