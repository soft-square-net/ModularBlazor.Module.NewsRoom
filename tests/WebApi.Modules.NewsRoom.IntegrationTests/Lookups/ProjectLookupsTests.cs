using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;
using soft.square.net.WebApi.Modules.NewsRoom.Web.Lookups;
using static soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Projects.ProjectScenario;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Lookups;

/// <summary>
/// <c>newsroom.projects</c> and <c>newsroom.project-states</c>: what they declare (checked the way the host checks a
/// module's lookups when it installs it; the host's engine is internal to the WebApi) and what the projects source
/// returns for whom, on SQLite with the filters and the order the host adds.
/// </summary>
public sealed class ProjectLookupsTests : IDisposable
{
    private readonly ProjectScenario _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Recorder Registered()
    {
        var recorder = new Recorder();
        new NewsRoomLookups().Register(recorder);
        return recorder;
    }

    [Fact]
    public void Projects_needs_the_projects_permission_and_filters_through_other_lookups()
    {
        var projects = Registered().Lookups.Single(l => l.Name == NewsRoomLookups.Projects);

        projects.Permission.ShouldBe(NewsRoomPermissions.Projects);
        projects.HasSource.ShouldBeTrue();
        projects.Filters.ShouldBe(
        [
            (nameof(PostProject.State), "newsroom.project-states"),
            (nameof(PostProject.ProposalUnitId), "organization.units"),
            (nameof(PostProject.SectionId), "organization.units"),
            (nameof(PostProject.PostKind), "dynamicfields.post-kinds"),
        ]);
        projects.KeyType.ShouldBe(typeof(Guid));
    }

    [Fact]
    public void Every_declared_field_is_a_property_the_host_accepts()
    {
        foreach (var lookup in Registered().Lookups) lookup.Check();
    }

    [Fact]
    public void Project_states_list_every_state_in_arabic_and_english_without_a_permission()
    {
        var states = Registered().Lookups.Single(l => l.Name == NewsRoomLookups.ProjectStates);

        states.Permission.ShouldBeNull();
        states.Cultures.ShouldContain("ar");
        ProjectStateRow.All.Select(s => s.State).ShouldBe(Enum.GetValues<ProjectState>());
        ProjectStateRow.All.ShouldAllBe(s => s.Name.Length > 0 && s.NameAr.Length > 0);
        ProjectStateRow.All.Select(s => s.Order).ShouldBeInOrder();
    }

    [Fact]
    public async Task A_follower_finds_the_projects_of_their_units_only()
    {
        var project = await _world.ProjectAsync();
        _world.Grant("politics-follower", NewsRoomPermissions.Projects, $"unit:{Politics}");
        _world.Grant("sport-follower", NewsRoomPermissions.Projects, $"unit:{Sport}");
        _world.Grant("chief", NewsRoomPermissions.Projects);

        (await TitlesAsync("politics-follower")).ShouldBe(["A story"]);
        (await IdsAsync("politics-follower")).ShouldBe([project.Id]);
        (await TitlesAsync("sport-follower")).ShouldBeEmpty();
        (await TitlesAsync("chief")).ShouldBe(["A story"]);
        (await TitlesAsync("author")).ShouldBe(["A story"]); // the proposal's author follows their own projects
        (await TitlesAsync("")).ShouldBeEmpty(); // not signed in
    }

    [Fact]
    public async Task The_filters_and_the_order_run_in_the_database()
    {
        var older = await _world.ProjectAsync();
        _world.Clock.Advance(TimeSpan.FromMinutes(5));
        var newer = await _world.ApproveAsync(await _world.SubmittedAsync("""{ "title": "Match report", "body": "Goals" }"""), Line(Sport));
        newer.IsSuccess.ShouldBeTrue();
        _world.Grant("chief", NewsRoomPermissions.Projects);

        (await TitlesAsync("chief")).ShouldBe(["Match report", "A story"]);
        (await TitlesAsync("chief", p => p.SectionId == Politics)).ShouldBe(["A story"]);
        (await TitlesAsync("chief", p => p.ProposalUnitId == Department)).ShouldBe(["Match report", "A story"]);
        (await TitlesAsync("chief", p => p.PostKind == "post.news")).ShouldBe(["Match report", "A story"]);
        (await TitlesAsync("chief", p => p.State == ProjectState.Killed)).ShouldBeEmpty();
        var state = Enum.Parse<ProjectState>(older.State);
        (await TitlesAsync("chief", p => p.State == state)).Count.ShouldBe(2);
        (await TitlesAsync("chief", p => p.Title.ToLower().Contains("match"))).ShouldBe(["Match report"]);
    }

    private Task<List<string>> TitlesAsync(string user, Expression<Func<PostProject, bool>>? filter = null) =>
        ReadAsync(user, filter, q => q.Select(p => p.Title));

    private Task<List<Guid>> IdsAsync(string user) => ReadAsync(user, null, q => q.Select(p => p.Id));

    /// <summary>The source as the host reads it for one request: then a filter, the lookup's order and a projection.</summary>
    private async Task<List<T>> ReadAsync<T>(string user, Expression<Func<PostProject, bool>>? filter,
        Func<IQueryable<PostProject>, IQueryable<T>> select)
    {
        var before = _world.User;
        _world.User = user;
        try
        {
            return await _world.RequestAsync(async r =>
            {
                var services = new ServiceCollection().AddSingleton(r.Db).AddSingleton(r.Access).BuildServiceProvider();
                var query = ProjectLookupSource.Query(services);
                if (filter is not null) query = query.Where(filter);
                return await select(query.OrderByDescending(p => p.CreatedAt)).ToListAsync(Ct);
            });
        }
        finally { _world.User = before; }
    }

    /// <summary>Records the declarations and checks them the way the host does when it installs the module.</summary>
    private sealed class Recorder : ILookupBuilder
    {
        public List<IRecorded> Lookups { get; } = [];

        public ILookupDefinitionBuilder<T> For<T>(string name) where T : class
        {
            name.ShouldMatch("^[a-z0-9-]+$");
            Lookups.ShouldNotContain(l => l.Name == name);
            var lookup = new Recorded<T>(name);
            Lookups.Add(lookup);
            return lookup;
        }
    }

    private interface IRecorded
    {
        string Name { get; }
        string? Permission { get; }
        bool HasSource { get; }
        Type? KeyType { get; }
        IReadOnlyList<string> Cultures { get; }
        IReadOnlyList<(string Property, string? ValueLookup)> Filters { get; }
        void Check();
    }

    private sealed class Recorded<T>(string name) : ILookupDefinitionBuilder<T>, IRecorded where T : class
    {
        private readonly List<string> _search = [], _columns = [], _cultures = [];
        private readonly List<(string, string?)> _filters = [];
        private bool _text;

        public string Name { get; } = name;
        public string? Permission { get; private set; }
        public bool HasSource { get; private set; }
        public Type? KeyType { get; private set; }
        public IReadOnlyList<string> Cultures => _cultures;
        public IReadOnlyList<(string Property, string? ValueLookup)> Filters => _filters;

        public ILookupDefinitionBuilder<T> Key<TKey>(Expression<Func<T, TKey>> key) { KeyType = typeof(TKey); return this; }
        public ILookupDefinitionBuilder<T> Text(Expression<Func<T, string>> text) { _text = true; return this; }
        public ILookupDefinitionBuilder<T> Text(string culture, Expression<Func<T, string>> text) { _cultures.Add(culture); return this; }
        public ILookupDefinitionBuilder<T> TextField(string property) { _text = true; _search.Add(property); return this; }
        public ILookupDefinitionBuilder<T> Render(Func<LookupItem, string> render) => this;
        public ILookupDefinitionBuilder<T> SearchOn(params string[] properties) { _search.AddRange(properties); return this; }
        public ILookupDefinitionBuilder<T> Where(Expression<Func<T, bool>> predicate) => this;
        public ILookupDefinitionBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> order, bool descending = false) => this;
        public ILookupDefinitionBuilder<T> ParentField(string property) => throw new NotSupportedException();
        public ILookupDefinitionBuilder<T> Hierarchy(string parentProperty, string? leafProperty = null) => throw new NotSupportedException();
        public ILookupDefinitionBuilder<T> FilterOn(string property, string? label = null, string? valueLookup = null) { _filters.Add((property, valueLookup)); return this; }
        public ILookupDefinitionBuilder<T> Columns(params string[] properties) { _columns.AddRange(properties); return this; }
        ILookupDefinitionBuilder<T> ILookupDefinitionBuilder<T>.Permission(string permission) { Permission = permission; return this; }
        public ILookupDefinitionBuilder<T> Label(string label, string? description = null) => this;
        public ILookupDefinitionBuilder<T> Source(Func<IServiceProvider, IQueryable<T>> source) { HasSource = true; return this; }
        public ILookupDefinitionBuilder<T> FieldLabel(string property, string culture, string label) => this;
        public ILookupDefinitionBuilder<T> ColumnDisplay(string property, string display) => this;

        public void Check()
        {
            KeyType.ShouldNotBeNull($"{Name} has no key");
            _text.ShouldBeTrue($"{Name} has no text");
            foreach (var field in _search) Property(field).PropertyType.ShouldBe(typeof(string), $"{Name}: search field {field}");
            foreach (var field in _filters.Select(f => f.Item1).Concat(_columns))
            {
                var type = Nullable.GetUnderlyingType(Property(field).PropertyType) ?? Property(field).PropertyType;
                (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(Guid) || type == typeof(DateTimeOffset))
                    .ShouldBeTrue($"{Name}: {field} is not a scalar");
            }
            _columns.Count.ShouldBeLessThanOrEqualTo(8);
            foreach (var (_, valueLookup) in _filters) valueLookup.ShouldNotBeNull($"{Name}: a filter without its lookup");
        }

        private static PropertyInfo Property(string name) =>
            typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new ShouldAssertException($"'{name}' is not a property of {typeof(T).Name}.");
    }
}
