using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Http;

/// <summary>
/// <see cref="IProposalForm"/> over DynamicFields' API, through the gateway (<c>NewsRoom:ApiBaseUrl</c>), as the caller
/// (who needs <c>dynamicfields.read</c>):
/// <list type="number">
/// <item><c>GET /api/dynamicfields/fields/proposal.default/versions/0</c>: the newest published version.</item>
/// <item><c>POST /api/dynamicfields/content/validate-node</c>: the values against that version.</item>
/// </list>
/// Nothing is cached, and nothing passes on a guess: only a report that says <c>"valid": true</c> does. A 404 means "not
/// published" only when it is DynamicFields' own problem naming the field; any other answer (a gateway's 404 included)
/// is unavailable.
/// </summary>
public sealed class DynamicFieldsProposalForm(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant,
    IOptions<NewsRoomOptions> options) : IProposalForm
{
    public const string FormPath = "/api/dynamicfields/fields/" + Proposal.FormKey + "/versions/0";
    public const string ValidatePath = "/api/dynamicfields/content/validate-node";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record VersionWire(FieldWire? Field);

    private sealed record FieldWire(string? Key, int Version);

    /// <summary>DynamicFields' <c>ContentReport</c>; <c>Valid</c> is nullable so that a body without it never passes.</summary>
    private sealed record ReportWire(bool? Valid, List<IssueWire>? Issues);

    private sealed record IssueWire(string? Path, string? Message);

    private sealed record ProblemWire(string? Detail);

    public async Task<FormCheck> CheckAsync(JsonElement values, CancellationToken ct)
    {
        var baseUrl = CallerRequest.Gateway(options.Value.ApiBaseUrl)
                      ?? throw new ProposalFormUnavailableException("NewsRoom:ApiBaseUrl is not set to an http(s) address");
        try
        {
            int version;
            using (var response = await SendAsync(HttpMethod.Get, baseUrl, FormPath, null, ct))
            {
                if (response.StatusCode == HttpStatusCode.NotFound && await IsAboutTheFormAsync(response, ct))
                    return new FormCheck.NotPublished();
                EnsureAnswered(response);
                var found = await response.Content.ReadFromJsonAsync<VersionWire>(Json, ct);
                if (found?.Field is not { Version: > 0 } field || field.Key != Proposal.FormKey)
                    throw new ProposalFormUnavailableException($"DynamicFields did not send a version of {Proposal.FormKey}");
                version = field.Version;
            }

            var body = new { field = Proposal.FormKey, fieldVersion = version, content = values, style = new { } };
            using var answer = await SendAsync(HttpMethod.Post, baseUrl, ValidatePath, body, ct);
            // The version was just read, so a 404 here is not a statement about the values.
            EnsureAnswered(answer);
            var report = await answer.Content.ReadFromJsonAsync<ReportWire>(Json, ct);
            if (report?.Valid is not { } valid) throw new ProposalFormUnavailableException("DynamicFields sent no report");

            var problems = (report.Issues ?? []).Select(i => new ProposalProblem(i.Path ?? "", i.Message ?? "Invalid.")).ToList();
            if (valid && problems.Count == 0) return new FormCheck.Valid(version);
            if (problems.Count == 0) problems.Add(new ProposalProblem("/content", "DynamicFields found the values invalid."));
            return new FormCheck.Invalid(problems);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new ProposalFormUnavailableException($"DynamicFields could not be reached: {e.Message}", e);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string baseUrl, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, baseUrl + path);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        request.Headers.CopyCaller(accessor, tenant);
        return await http.SendAsync(request, ct);
    }

    private static void EnsureAnswered(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new ProposalFormUnavailableException($"DynamicFields answered {(int)response.StatusCode} {response.ReasonPhrase}");
    }

    /// <summary>DynamicFields' own 404 names the field in its problem details; a 404 from anything else does not.</summary>
    private static async Task<bool> IsAboutTheFormAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json") return false;
        var problem = await response.Content.ReadFromJsonAsync<ProblemWire>(Json, ct);
        return problem?.Detail?.Contains($"'{Proposal.FormKey}'", StringComparison.Ordinal) == true;
    }
}
