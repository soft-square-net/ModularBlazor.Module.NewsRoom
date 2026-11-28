using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using soft.square.net.NewsRoom.Contracts;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.NewsRoom.Core;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate.Specifications;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Live;

/// <summary>
/// Tells the boards that a proposal or a project changed. It listens to NewsRoom's own events, which the platform delivers
/// back once the change is committed, whether a person or another module's event made it. Live messages are best effort:
/// a failure is logged and never fails the delivery.
/// </summary>
public sealed class LiveNudgeHandler(IReadRepository<Proposal> proposals, IReadRepository<PostProject> projects,
    IServiceProvider services, ILogger<LiveNudgeHandler> log) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<string> Patterns { get; } =
    [
        NewsRoomEventTypes.ProposalSubmitted, NewsRoomEventTypes.ProposalDecided, NewsRoomEventTypes.ProjectStateChanged,
        NewsRoomEventTypes.ProjectApproved, NewsRoomEventTypes.ProjectDetailsChanged
    ];

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        // Optional: a host without the live hub has no notifier.
        if (services.GetService<ILiveNotifier>() is not { } live) return;
        try
        {
            var id = envelope.Subject[(envelope.Subject.IndexOf(':') + 1)..];
            if (envelope.Subject.StartsWith("proposal:", StringComparison.Ordinal))
            {
                if (int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    && await proposals.FirstOrDefaultAsync(new ProposalByIdSpec(number), ct) is { } proposal
                    && proposal.State != ProposalState.Draft)
                    await SendAsync(live, NewsRoomLive.ProposalChanged,
                        new ProposalNudge(proposal.Id, proposal.State.ToString(), proposal.Version, proposal.UnitId), ct,
                        proposal.UnitPath);
            }
            else if (Guid.TryParse(id, out var key) && await projects.FirstOrDefaultAsync(new ProjectByIdSpec(key), ct) is { } project)
            {
                // The Section follows it, and the proposal's unit moderates it.
                await SendAsync(live, NewsRoomLive.ProjectChanged,
                    new ProjectNudge(project.Id, project.State.ToString(), project.Version, project.SectionId), ct,
                    project.SectionPath, project.ProposalUnitPath);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "No live message for {Type} {Subject}: {Reason}", envelope.Type, envelope.Subject, e.Message);
        }
    }

    /// <summary>To the board and the platform topic of each unit on the paths, once each.</summary>
    private static async Task SendAsync<T>(ILiveNotifier live, string type, T nudge, CancellationToken ct, params string[] paths)
    {
        var payload = JsonSerializer.SerializeToElement(nudge, Json);
        var units = paths.SelectMany(UnitTree.NearestFirst).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in units)
        {
            await live.PublishAsync(LiveTopics.Of(NewsRoomLive.Module, NewsRoomLive.BoardKind, unit), type, payload, null, ct);
            await live.PublishAsync(LiveTopics.Unit(unit), type, payload, null, ct);
        }
    }
}
