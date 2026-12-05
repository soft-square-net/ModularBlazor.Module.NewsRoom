// NewsRoom walkthrough demo app host (DEVELOPMENT ONLY, local machine): the platform with a YARP gateway, one core
// pool, RabbitMQ, the Blazor client host, Elsa Studio and the public site host name. Start it with demo.ps1, which passes the ports
// and the generated passwords. Modules are NOT loaded from build output: install.ps1 uploads them.
using Aspire.Hosting.Yarp;
using Aspire.Hosting.Yarp.Transforms;

var builder = DistributedApplication.CreateBuilder(args);

static string Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException($"{name} is not set. Start the demo with demo.ps1.");

var IdentityPort = int.Parse(Setting("DEMO_IDENTITY_PORT"));
var GatewayPort = int.Parse(Setting("DEMO_GATEWAY_PORT"));
var ClientPort = int.Parse(Setting("DEMO_CLIENT_PORT"));
var CorePort = GatewayPort + 1;
var Issuer = $"http://localhost:{IdentityPort}/";
var ClientOrigin = $"http://localhost:{ClientPort}";
var GatewayUrl = $"http://localhost:{GatewayPort}";
var demoPassword = Setting("DEMO_PASSWORD");
var studioFolder = Setting("DEMO_STUDIO_DIR");
string[] siteHosts = ["acme.localhost"];

var clientSecret = builder.AddParameter("elsa-client-secret", Setting("DEMO_ELSA_SECRET"), secret: true);
// Each connector signs in as itself, with its own secret, so none of them can act as the workflow engine.
// service-grants.ps1 gives each the grants it needs.
var organizationSecret = builder.AddParameter("organization-connector-secret", Setting("DEMO_ORGANIZATION_SECRET"), secret: true);
var shiftsSecret = builder.AddParameter("shifts-organization-secret", Setting("DEMO_SHIFTS_SECRET"), secret: true);
var designerSecret = builder.AddParameter("contentdesigner-service-secret", Setting("DEMO_CONTENTDESIGNER_SECRET"), secret: true);
// Content reads fields, section terms and concepts for readers without a sign-in as its own client.
var renderSecret = builder.AddParameter("content-render-secret", Setting("DEMO_CONTENTRENDER_SECRET"), secret: true);
// Impersonation asks the identity service for acting tickets as its own client, webapi-impersonation.
var impersonationSecret = builder.AddParameter("impersonation-secret", Setting("DEMO_IMPERSONATION_SECRET"), secret: true);
const string OrganizationClient = "organization-connector";
const string ShiftsClient = "shifts-organization";
const string DesignerClient = "contentdesigner-service";
const string RenderClient = "content-render";

var tenantData = builder.AddPostgres("tenant-data").WithDataVolume("newsroomdemo-full-data");
var tenantStore = tenantData.AddDatabase("TenantStore", databaseName: "PlaygroundTenants");
var identityDb = tenantData.AddDatabase("identity-db", databaseName: "identity");
var broker = builder.AddRabbitMQ("broker");

var identity = builder.AddProject<Projects.WebApi_Identity_Server>("identity", launchProfileName: null)
    .WithHttpEndpoint(port: IdentityPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Identity__Issuer", Issuer)
    .WithEnvironment("Identity__BlazorClient__RedirectUris__2", ClientOrigin + "/authentication/login-callback")
    .WithEnvironment("Identity__BlazorClient__PostLogoutRedirectUris__2", ClientOrigin + "/authentication/logout-callback")
    .WithEnvironment("Cors__AllowedOrigins__0", GatewayUrl)
    .WithEnvironment("Cors__AllowedOrigins__1", ClientOrigin)
    .WithEnvironment("Identity__ElsaClient__ClientId", "elsa-workflows")
    .WithEnvironment("Identity__ElsaClient__ClientSecret", clientSecret)
    .WithEnvironment("Identity__ServiceClients__0__ClientId", OrganizationClient)
    .WithEnvironment("Identity__ServiceClients__0__ClientSecret", organizationSecret)
    .WithEnvironment("Identity__ServiceClients__0__DisplayName", "Organization connector")
    .WithEnvironment("Identity__ServiceClients__1__ClientId", ShiftsClient)
    .WithEnvironment("Identity__ServiceClients__1__ClientSecret", shiftsSecret)
    .WithEnvironment("Identity__ServiceClients__1__DisplayName", "Shifts: read Organization's units")
    .WithEnvironment("Identity__ServiceClients__2__ClientId", DesignerClient)
    .WithEnvironment("Identity__ServiceClients__2__ClientSecret", designerSecret)
    .WithEnvironment("Identity__ServiceClients__2__DisplayName", "Content Designer")
    .WithEnvironment("Identity__ServiceClients__3__ClientId", RenderClient)
    .WithEnvironment("Identity__ServiceClients__3__ClientSecret", renderSecret)
    .WithEnvironment("Identity__ServiceClients__3__DisplayName", "Content public renders")
    .WithEnvironment("Identity__ImpersonationClient__ClientSecret", impersonationSecret)
    // Registers Elsa Studio's two sign-in clients (the designer, and the read-only run viewer) for the gateway.
    .WithStudioRedirects(GatewayUrl)
    .WithExtraPeople(demoPassword)
    .WithReference(identityDb, connectionName: "identity").WaitFor(identityDb)
    .WithHttpHealthCheck("/health");

var data = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, ".data"));

const string Org = "Modules__Settings__organization__Organization__";
const string ShiftsOrg = "Modules__Settings__shifts__Shifts__Organization__";
var core = builder.AddProject<Projects.WebApi>("core", launchProfileName: null)
    .WithHttpEndpoint(port: CorePort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true")
    .WithEnvironment("Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command", "Warning")
    .WithEnvironment("Modules__Pool", "core")
    .WithEnvironment("Modules__Role", "Api")
    .WithEnvironment("Modules__Path", Path.Combine(data, "catalog"))
    .WithEnvironment("Modules__Settings__client-modules__ClientModules__Path", Path.Combine(data, "client-modules"))
    .WithReference(broker).WaitFor(broker)
    .WithReference(tenantStore).WaitFor(tenantStore)
    .WithEnvironment("DatabaseServers__TenantStore__Provider", "PostgreSql")
    .WithReference(tenantData)
    .WithEnvironment("DatabaseServers__tenant-data__Provider", "PostgreSql")
    .WithEnvironment("Identity__ElsaClient__ClientId", "elsa-workflows")
    .WithEnvironment("Identity__ElsaClient__ClientSecret", clientSecret)
    // Demo workaround for an open bug: the host erases these two Elsa settings when it has no value of its own.
    .WithEnvironment("Elsa__IdentityAuthority", Issuer)
    .WithEnvironment("Elsa__PlatformApiBaseUrl", GatewayUrl)
    // One workflow engine per tenant: each tenant's workflows are in the "elsa" schema of its own PostgreSQL database.
    .WithEnvironment("Modules__Settings__elsa__Elsa__PerTenantDatabases", "true")
    // The press filter, to show press users limited to their own press. Off by default in the module and NOT approved
    // for production: it also lets whole-tenant holders read more of runs (Module.Elsa, docs/content-workflows.md).
    .WithEnvironment("Modules__Settings__elsa__Elsa__PressFilter", "true")
    // Where the run timeline asks the record's module whether the caller may see the post.
    .WithEnvironment("Runs__RecordCheckBaseUrl", GatewayUrl)
    .WithEnvironment("Auth__Authority", Issuer)
    .WithEnvironment("Auth__Audience", "modular-webapi")
    .WithEnvironment("Cors__AllowedOrigins__0", ClientOrigin)
    .WithEnvironment("Platform__DeploymentId", "newsroomdemo")
    .WithEnvironment("Tenancy__Seeds__Interval", "00:00:15")
    // Organization: this deployment is the central service and its own connector.
    .WithEnvironment(Org + "Mode", "Central")
    .WithEnvironment(Org + "TrustedIssuers", Issuer)
    .WithEnvironment(Org + "ServiceClients", OrganizationClient)
    .WithEnvironment(Org + "CentralUrl", GatewayUrl + "/api/organization/")
    .WithEnvironment(Org + "TokenEndpoint", Issuer + "connect/token")
    .WithEnvironment(Org + "ClientId", OrganizationClient)
    .WithEnvironment(Org + "ClientScope", "api")
    .WithEnvironment(Org + "ClientSecret", organizationSecret)
    .WithEnvironment(Org + "PollInterval", "00:00:10")
    .WithEnvironment(ShiftsOrg + "BaseUrl", GatewayUrl + "/")
    .WithEnvironment(ShiftsOrg + "TokenEndpoint", Issuer + "connect/token")
    .WithEnvironment(ShiftsOrg + "ClientId", ShiftsClient)
    .WithEnvironment(ShiftsOrg + "ClientScope", "api")
    .WithEnvironment(ShiftsOrg + "ClientSecret", shiftsSecret)
    // Host settings, so ContentDesigner's secret is never written to the module catalog.
    .WithEnvironment("Modules__Settings__contentdesigner__ContentDesigner__ServiceClientId", DesignerClient)
    .WithEnvironment("Modules__Settings__contentdesigner__ContentDesigner__ServiceClientSecret", designerSecret)
    .WithEnvironment("Modules__Settings__content__Content__Render__ServiceClientId", RenderClient)
    .WithEnvironment("Modules__Settings__content__Content__Render__ServiceClientSecret", renderSecret)
    .WithEnvironment("Modules__Settings__impersonation__Impersonation__Identity__ClientSecret", impersonationSecret)
    .WithDevGrants()
    .WaitFor(identity)
    .WithHttpHealthCheck("/health");

var client = builder.AddProject<Projects.ModularBlazor_BlzWebClient>("blzwebclient", launchProfileName: null)
    .WithHttpEndpoint(port: ClientPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development");

var studio = builder.AddProject<Projects.StudioHost>("elsa-studio", launchProfileName: null)
    .WithHttpEndpoint()
    .WithEnvironment("DEMO_STUDIO_DIR", studioFolder);

builder.AddYarp("gateway")
    .WithHostPort(GatewayPort)
    .WithConfiguration(yarp =>
    {
        var coreCluster = yarp.AddCluster("core", new object[] { core.GetEndpoint("http") });
        var clientHost = yarp.AddCluster(client.GetEndpoint("http"));

        // Elsa Studio, on the same origin as /api/elsa/. Only the gateway itself and the Blazor client may frame it.
        yarp.AddRoute("/studio/elsa/{**catch-all}", yarp.AddCluster(studio.GetEndpoint("http")))
            .WithTransformPathRemovePrefix("/studio/elsa")
            .WithTransformResponseHeader("Content-Security-Policy", $"frame-ancestors 'self' {ClientOrigin}", append: false);

        // The API host names (no order on any route).
        yarp.AddRoute("/hubs/live", coreCluster);
        yarp.AddRoute("/api/elsa/{**catch-all}", coreCluster);
        yarp.AddRoute("/{**catch-all}", coreCluster);

        // The site host names: Module.Site README, with the stylesheet route of Platform#64 (the brief).
        yarp.AddRoute("/{**catch-all}", coreCluster).WithMatchHosts(siteHosts).WithOrder(-1)
            .WithTransformPathPrefix("/api/site/web")
            .WithTransformRequestHeaderRemove("X-Tenant");
        yarp.AddRoute("/_content/soft.square.net.UI.MudTail/css/{**rest}", clientHost).WithMatchHosts(siteHosts).WithOrder(-2);
        yarp.AddRoute("/api/storage/public/{**catch-all}", coreCluster).WithMatchHosts(siteHosts).WithOrder(-2)
            .WithTransformRequestHeaderRemove("X-Tenant");
        yarp.AddRoute("/api/storage/links/{**catch-all}", coreCluster).WithMatchHosts(siteHosts).WithOrder(-2)
            .WithTransformRequestHeaderRemove("X-Tenant");
    })
    .WithReference(core).WaitFor(core)
    .WithReference(client).WaitFor(client)
    .WithReference(studio).WaitFor(studio);

builder.Build().Run();

internal static class Playground
{
    public static IResourceBuilder<ProjectResource> WithStudioRedirects(this IResourceBuilder<ProjectResource> identity, string gateway)
    {
        foreach (var client in (string[])["ElsaStudioClient", "ElsaViewerClient"])
            identity.WithEnvironment($"Identity__{client}__RedirectUris__0", gateway + "/studio/elsa/authentication/login-callback")
                .WithEnvironment($"Identity__{client}__PostLogoutRedirectUris__0", gateway + "/studio/elsa/authentication/logout-callback");
        return identity;
    }

    // DEVELOPMENT ONLY: one acme member per newsroom role.
    public static IResourceBuilder<ProjectResource> WithExtraPeople(this IResourceBuilder<ProjectResource> identity, string password)
    {
        var people = new (string Email, string Name)[]
        {
            ("moderator@modular.local", "Mona Haddad"), ("reporter@modular.local", "Rami Saleh"),
            ("writer@modular.local", "Wafa Karim"), ("manager@modular.local", "Magdi Nasser"),
            ("desk@modular.local", "Dina Farouk"), ("member@modular.local", "Maged Adel"),
            ("reviewer@modular.local", "Rana Aziz"), ("sportlead@modular.local", "Samir Nabil"),
        };
        for (var i = 0; i < people.Length; i++)
            identity.WithEnvironment($"Identity__Seed__Users__{i + 3}__Email", people[i].Email)
                .WithEnvironment($"Identity__Seed__Users__{i + 3}__Password", password)
                .WithEnvironment($"Identity__Seed__Users__{i + 3}__DisplayName", people[i].Name)
                .WithEnvironment($"Identity__Seed__Users__{i + 3}__Memberships__0__Tenant", "acme")
                .WithEnvironment($"Identity__Seed__Users__{i + 3}__Memberships__0__Role", "member");

        // The super admin (seed user 0, admin@modular.local, platform-admin) sets up the organizations. Tenant
        // permissions need a tenant, so it also joins acme as a tenant admin: signed in to acme it gets the admin
        // grants below (ContentDesigner and the Elsa workflow permissions) to test and design the content workflows.
        // Its tokens without a tenant stay platform-only.
        identity.WithEnvironment("Identity__Seed__Users__0__Memberships__0__Tenant", "acme")
            .WithEnvironment("Identity__Seed__Users__0__Memberships__0__Role", "tenant-admin")
            .WithEnvironment("Identity__Seed__Users__0__Memberships__0__DisplayName", "Platform Admin (Acme)");
        return identity;
    }

    // Standing grants only for the administrators and the little each person needs outside a shift; the working rights
    // come from shift roles and API grants, so "must not see" checks mean something. member@ gets nothing.
    public static IResourceBuilder<ProjectResource> WithDevGrants(this IResourceBuilder<ProjectResource> pool)
    {
        string[] admin =
        [
            "access.grants.manage", "workflow.view", "workflow.design", "workflow.run", "content.*", "shifts.*",
            "dynamicfields.*", "newsroom.*", "storage.*", "contentdesigner.*", "keywords.*", "org.*", "taxonomies.*",
            // Act as any demo member (Impersonation): the admin must hold every right the member holds.
            "impersonation.*"
        ];
        var grants = new (string Tenant, string Email, string[] Permissions)[]
        {
            ("acme", "acme-admin@modular.local", admin),
            ("acme", "admin@modular.local", admin), // the super admin, in acme: see WithExtraPeople
            ("acme", "reporter@modular.local", ["newsroom.propose", "content.author", "dynamicfields.read", "org.read", "storage.access", "keywords.read"]),
            ("acme", "moderator@modular.local", ["content.author", "dynamicfields.read", "org.read", "keywords.read", "storage.access"]),
            ("acme", "writer@modular.local", ["content.author", "dynamicfields.read", "org.read", "storage.access", "keywords.read"]),
            ("acme", "editor@modular.local", ["dynamicfields.read", "org.read"]),
            ("acme", "desk@modular.local", ["dynamicfields.read", "org.read", "storage.access", "keywords.read"]),
            ("acme", "reviewer@modular.local", ["dynamicfields.read", "org.read"]),
            // The sport desk's head. Their workflow and NewsRoom rights are for the sport press only: seed.ps1 grants
            // those through the API, since a development grant is always for the whole tenant.
            ("acme", "sportlead@modular.local", ["dynamicfields.read", "org.read"]),
        };
        for (var g = 0; g < grants.Length; g++)
        {
            pool.WithEnvironment($"Access__DevGrants__{g}__Tenant", grants[g].Tenant)
                .WithEnvironment($"Access__DevGrants__{g}__Email", grants[g].Email);
            for (var i = 0; i < grants[g].Permissions.Length; i++)
                pool.WithEnvironment($"Access__DevGrants__{g}__Permissions__{i}", grants[g].Permissions[i]);
        }
        return pool;
    }
}
