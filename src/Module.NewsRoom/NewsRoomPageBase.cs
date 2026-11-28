using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.WebApi.Modules.NewsRoom.Client;

namespace soft.square.net.Module.NewsRoom;

/// <summary>
/// What every page of this module shares: the API client on the host's "WebApi" HttpClient (the gateway, with the
/// access token), the texts (English keys, Arabic in i18n/ar.json), one-call-at-a-time state and readable errors.
/// </summary>
public abstract class NewsRoomPageBase : ComponentBase
{
    [Inject] protected IHttpClientFactory HttpClients { get; set; } = default!;
    [Inject] protected IStringLocalizerFactory Texts { get; set; } = default!;
    [Inject] protected MudTailRuntime MudTail { get; set; } = default!;

    /// <summary>The module's texts: <c>L["English text"]</c>.</summary>
    protected IStringLocalizer L => Texts.Create(typeof(NewsRoomPageBase));

    /// <summary>The module's routes (/api/newsroom/...) reach the pool that runs the module through the gateway.</summary>
    protected NewsRoomClient Api => new(HttpClients.CreateClient(HttpClientNames.WebApi));

    protected bool Busy { get; private set; }
    protected string? Error { get; set; }

    /// <summary>Runs one API call: busy flag, error message and toast.</summary>
    protected async Task<bool> RunAsync(Func<Task> call)
    {
        Busy = true;
        Error = null;
        StateHasChanged();
        try
        {
            await call();
            return true;
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect(); // the session ended: sign in again and come back
            return false;
        }
        catch (Exception ex)
        {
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
    private string Describe(Exception ex) => ex switch
    {
        NewsRoomApiException { StatusCode: 401 } => L["Sign in again: the access token was not accepted."],
        NewsRoomApiException { StatusCode: 403 } api =>
            ProblemDetail(api) ?? L["Your account lacks the permission for this in this organisation."],
        NewsRoomApiException api => ProblemDetail(api) ?? L["The request failed ({0}).", api.StatusCode],
        HttpRequestException => L["The server cannot be reached."],
        _ => ex.Message,
    };

    /// <summary>The "detail" (else "title") of a problem-details response body, if it is one.</summary>
    private static string? ProblemDetail(NewsRoomApiException api)
    {
        if (string.IsNullOrWhiteSpace(api.Response) || !api.Response.TrimStart().StartsWith('{')) return null;
        try
        {
            using var json = JsonDocument.Parse(api.Response);
            foreach (var name in new[] { "detail", "title" })
                if (json.RootElement.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } text)
                    return text;
        }
        catch (JsonException) { }
        return null;
    }

    protected static string When(DateTimeOffset? at) =>
        at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "";
}
