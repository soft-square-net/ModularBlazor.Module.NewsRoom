using System.Text.Json;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>
/// The author changes a draft or a returned proposal; <paramref name="Version"/> is the version they read. Moving it to
/// another unit needs the right to propose there.
/// </summary>
public sealed record EditProposalCommand(int Id, int Version, Guid UnitId, JsonElement Values, IReadOnlyList<string>? SuggestedCategories)
    : ICommand<Result<ProposalDto>>;

public sealed class EditProposalHandler(IRepository<Proposal> proposals, ProposalAccess access, TimeProvider clock)
    : ICommandHandler<EditProposalCommand, Result<ProposalDto>>
{
    public async ValueTask<Result<ProposalDto>> Handle(EditProposalCommand command, CancellationToken ct)
    {
        var loaded = await proposals.OwnAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProposalDto)!);
        var proposal = loaded.Value;

        var unitPath = proposal.UnitPath;
        if (command.UnitId != proposal.UnitId)
        {
            var unit = await access.UnitToProposeInAsync(command.UnitId, ct);
            if (!unit.IsSuccess) return unit.Map(_ => default(ProposalDto)!);
            unitPath = unit.Value.Path;
        }
        else
        {
            var allowed = await access.RequireAsync(NewsRoomPermissions.Propose, proposal.UnitId, proposal.UnitPath, ct);
            if (!allowed.IsSuccess) return allowed.As<ProposalDto>();
        }

        proposal.Edit(access.UserId!, command.UnitId, unitPath, command.Values, command.SuggestedCategories, clock.GetUtcNow());
        await proposals.UpdateAsync(proposal, ct);
        return ProposalDto.From(proposal);
    }
}
