using System.Globalization;

namespace soft.square.net.NewsRoom.Contracts;

/// <summary>
/// NewsRoom's live messages. They only say that something changed: read it again through the API, which applies who may
/// see what. Each goes to the board of the unit concerned and of every unit above it, and to the platform's
/// <c>unit:{id}</c> topics of the same units. Drafts of proposals send nothing.
/// <para>A project's change also goes to its draft post's topic in Content (<c>content:post:{id}</c>), with no data: the
/// post's studio then reads the workflow and its right to publish again.</para>
/// </summary>
public static class NewsRoomLive
{
    public const string Module = NewsRoomEventTypes.Source;

    /// <summary>
    /// The topic kind of a unit's board: <c>newsroom:board:{32-digit unit id}</c>, for whoever moderates, follows, manages
    /// or runs the workflows of the unit or of one above it.
    /// </summary>
    public const string BoardKind = "board";

    /// <summary>Data: <see cref="ProposalNudge"/>.</summary>
    public const string ProposalChanged = "newsroom.proposal.changed";

    /// <summary>Data: <see cref="ProjectNudge"/>.</summary>
    public const string ProjectChanged = "newsroom.project.changed";

    public static string BoardTopic(Guid unitId) => $"{Module}:{BoardKind}:{unitId.ToString("N", CultureInfo.InvariantCulture)}";
}

/// <param name="UnitId">The proposal's unit.</param>
public sealed record ProposalNudge(int Id, string State, int Version, Guid UnitId);

/// <param name="UnitId">The project's Section.</param>
public sealed record ProjectNudge(Guid Id, string State, int Version, Guid UnitId);
