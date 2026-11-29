using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Localization;
using soft.square.net.Module.NewsRoom.Model;
using soft.square.net.Module.NewsRoom.Services;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Live;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.WebApi.Modules.NewsRoom.Client;

namespace soft.square.net.Module.NewsRoom;

/// <summary>Which lists a page needs for names and pickers.</summary>
[Flags]
public enum Lists
{
    None = 0,
    Units = 1,
    Categories = 2,
    Kinds = 4,
}

/// <summary>
/// What every page of this module shares: the API client on the host's "WebApi" HttpClient (the gateway, with the
/// access token), the texts (English keys, Arabic in i18n/ar.json), the caller's access, names for ids,
/// one-call-at-a-time state, readable errors and the live boards.
/// </summary>
public abstract class NewsRoomPageBase : ComponentBase, IAsyncDisposable
{
    [Inject] protected IHttpClientFactory HttpClients { get; set; } = default!;
    [Inject] protected IStringLocalizerFactory Texts { get; set; } = default!;
    [Inject] protected MudTailRuntime MudTail { get; set; } = default!;
    [Inject] protected NavigationManager Nav { get; set; } = default!;
    [Inject] protected ILiveChannel Live { get; set; } = default!;

    private IStringLocalizer? _l;

    /// <summary>The module's texts: <c>L["English text"]</c>.</summary>
    protected IStringLocalizer L => _l ??= Texts.Create(typeof(NewsRoomPageBase));

    private HttpClient? _http;
    private HttpClient Http => _http ??= HttpClients.CreateClient(HttpClientNames.WebApi);

    /// <summary>The module's routes (/api/newsroom/...) reach the pool that runs the module through the gateway.</summary>
    protected NewsRoomClient Api => new(Http);

    protected NewsRoomDirectory Directory => new(Http);

    protected Names Names { get; } = new(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    protected Access Access { get; private set; } = Access.None;

    /// <summary>Lists that could not be read, as sentences the page shows once.</summary>
    protected List<string> Notes { get; } = [];

    protected bool Busy { get; private set; }
    protected string? Error { get; set; }

    /// <summary>The problems of the last 422, by value.</summary>
    protected IReadOnlyList<FieldProblem> Problems { get; set; } = [];

    /// <summary>The HTTP status of the last failed call, or null.</summary>
    protected int? FailedStatus { get; private set; }

    /// <summary>The caller's access and the lists the page needs. Call inside <see cref="RunAsync"/>.</summary>
    protected async Task LoadContextAsync(Lists lists)
    {
        Notes.Clear();
        try
        {
            var mine = await Api.GetMyAccessAsync();
            Access = new Access(mine.UserId,
                mine.Permissions.Select(p => new Reach(p.Permission, p.TenantWide, [.. p.UnitIds], p.PressIds?.ToList())));
        }
        catch (NewsRoomApiException e) when (e.StatusCode == 403)
        {
            Access = Access.None;
        }

        var directory = Directory;
        if (lists.HasFlag(Lists.Units))
        {
            var units = await directory.UnitsAsync();
            if (units.Value is { } found) Names.SetUnits(found);
            else Notes.Add(L["Unit names could not be read from Organization ({0}).", units.Failed ?? 0]);
        }

        if (lists.HasFlag(Lists.Categories))
        {
            var categories = await directory.CategoriesAsync();
            var presses = await directory.PressesAsync();
            if (categories.Value is { } found) Names.SetCategories(found, presses.Value ?? []);
            else Notes.Add(L["Category names could not be read from Contents ({0}).", categories.Failed ?? 0]);
        }

        if (lists.HasFlag(Lists.Kinds))
        {
            var kinds = await directory.KindsAsync();
            if (kinds.Value is { } found) Names.SetKinds(found);
            else Notes.Add(L["Post kinds could not be read from DynamicFields ({0}).", kinds.Failed ?? 0]);
        }
    }

    private readonly HashSet<Guid> _peopleAsked = [];

    /// <summary>
    /// Learns the names of the members of these units. Organization has no "name of a user id": only members of units the
    /// caller may read are named, the others keep a short id.
    /// </summary>
    protected async Task LoadPeopleAsync(IEnumerable<Guid> unitIds)
    {
        foreach (var unitId in unitIds.Where(_peopleAsked.Add).ToList())
        {
            var members = await Directory.MembersAsync(unitId);
            if (members.Value is { } found) Names.AddPeople(found);
        }
    }

    /// <summary>The unit ids on a stored path, for <see cref="LoadPeopleAsync"/>.</summary>
    protected static IEnumerable<Guid> UnitsOn(string? path) =>
        (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Guid.TryParse(p, out var id) ? id : (Guid?)null).OfType<Guid>();

    /// <summary>Runs one API call: busy flag, error message and toast.</summary>
    protected async Task<bool> RunAsync(Func<Task> call, string? success = null)
    {
        Busy = true;
        Error = null;
        FailedStatus = null;
        Problems = [];
        StateHasChanged();
        try
        {
            await call();
            if (success is not null) await MudTail.ToastAsync(success, "success");
            return true;
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect(); // the session ended: sign in again and come back
            return false;
        }
        catch (Exception ex)
        {
            FailedStatus = (ex as NewsRoomApiException)?.StatusCode;
            Problems = ProblemsOf(ex);
            Error = Describe(ex);
            await MudTail.ToastAsync(Error, "error");
            return false;
        }
        finally
        {
            Busy = false;
            StateHasChanged();
        }
    }

    /// <summary>The API's own explanation (problem details) when it gave one, else a text for the status.</summary>
    protected string Describe(Exception ex) => ex switch
    {
        NewsRoomApiException { StatusCode: 401 } => L["Sign in again: the access token was not accepted."],
        NewsRoomApiException { StatusCode: 403 } api =>
            Detail(api) ?? L["Your account lacks the permission for this in this organisation."],
        NewsRoomApiException { StatusCode: 422 } => L["The proposal is not valid yet: see the marked values."],
        NewsRoomApiException api => Detail(api) ?? L["The request failed ({0}).", api.StatusCode],
        HttpRequestException => L["The server cannot be reached."],
        _ => ex.Message,
    };

    // A response the API declares (422) arrives deserialized and without its text; every other one as text.
    private static string? Detail(NewsRoomApiException api) =>
        api is NewsRoomApiException<ProblemDetails> typed ? typed.Result.Detail : ApiProblem.Parse(api.Response).Detail;

    private static IReadOnlyList<FieldProblem> ProblemsOf(Exception ex) => ex switch
    {
        NewsRoomApiException<ProblemDetails> typed
            when typed.Result.AdditionalProperties.TryGetValue("problems", out var value) && value is JsonElement list =>
            ApiProblem.Read(list),
        NewsRoomApiException api => ApiProblem.Parse(api.Response).Problems,
        _ => [],
    };

    protected static string When(DateTimeOffset? at) =>
        at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "";

    // ---- Live boards ----------------------------------------------------------------------------------------------

    private readonly Dictionary<string, IAsyncDisposable> _boards = new(StringComparer.Ordinal);
    private readonly HashSet<string> _refused = new(StringComparer.Ordinal);
    private CancellationTokenSource? _pending;
    private bool _disposed;

    /// <summary>
    /// Follows these units' boards: after a message (or a reconnect) <see cref="OnBoardChangedAsync"/> runs once things
    /// have been quiet for a moment. A board the server refuses is left out; the page still works, it only stays still.
    /// </summary>
    protected async Task WatchBoardsAsync(IEnumerable<Guid> unitIds)
    {
        var wanted = unitIds.Select(LiveBoards.Topic).Distinct(StringComparer.Ordinal).Take(LiveBoards.Most).ToList();
        foreach (var gone in _boards.Keys.Except(wanted).ToList())
        {
            await _boards[gone].DisposeAsync();
            _boards.Remove(gone);
        }

        foreach (var topic in wanted.Where(t => !_boards.ContainsKey(t) && !_refused.Contains(t)))
        {
            if (_disposed) return;
            try
            {
                var board = await Live.SubscribeAsync(topic, _ => NudgedAsync(), null,
                    new LiveSubscribeOptions { OnResync = _ => NudgedAsync() });
                if (_disposed) await board.DisposeAsync(); // closed while subscribing
                else _boards[topic] = board;
            }
            catch (LiveSubscriptionException)
            {
                _refused.Add(topic);
            }
        }
    }

    private async Task NudgedAsync()
    {
        if (_disposed) return;
        var mine = new CancellationTokenSource();
        Interlocked.Exchange(ref _pending, mine)?.Cancel();
        try
        {
            await Task.Delay(LiveBoards.Quiet, mine.Token);
        }
        catch (OperationCanceledException)
        {
            return; // a newer message took over
        }

        await InvokeAsync(async () =>
        {
            if (_disposed) return;
            await OnBoardChangedAsync();
            StateHasChanged();
        });
    }

    /// <summary>Something on a followed board changed: reload through the API.</summary>
    protected virtual Task OnBoardChangedAsync() => Task.CompletedTask;

    public virtual async ValueTask DisposeAsync()
    {
        _disposed = true;
        _pending?.Cancel();
        var boards = _boards.Values.ToList();
        _boards.Clear();
        foreach (var board in boards) await board.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
