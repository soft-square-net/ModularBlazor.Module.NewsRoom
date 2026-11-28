using System.Text.Json;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>
/// Start a draft in a unit; the caller becomes its author. The values are not checked against the form yet: a draft may
/// be incomplete.
/// </summary>
public sealed record CreateProposalCommand(Guid UnitId, JsonElement Values, IReadOnlyList<string>? SuggestedCategories)
    : ICommand<Result<ProposalDto>>;

public sealed class CreateProposalHandler(IRepository<Proposal> proposals, ProposalAccess access, TimeProvider clock)
    : ICommandHandler<CreateProposalCommand, Result<ProposalDto>>
{
    public async ValueTask<Result<ProposalDto>> Handle(CreateProposalCommand command, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<ProposalDto>.Unauthorized("Sign in first.");

        var unit = await access.UnitToProposeInAsync(command.UnitId, ct);
        if (!unit.IsSuccess) return unit.Map(_ => default(ProposalDto)!);

        var proposal = await proposals.AddAsync(
            Proposal.Create(me, unit.Value.Id, unit.Value.Path, command.Values, command.SuggestedCategories, clock.GetUtcNow()), ct);
        return ProposalDto.From(proposal);
    }
}
