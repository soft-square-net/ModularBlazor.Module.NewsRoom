using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>A moderator sends a submitted proposal back to its author, with a note saying what to change.</summary>
public sealed record ReturnProposalCommand(int Id, int Version, string? Note) : ICommand<Result<ProposalDto>>;

/// <summary>A moderator refuses a submitted proposal for good; the note is optional.</summary>
public sealed record CancelProposalCommand(int Id, int Version, string? Note) : ICommand<Result<ProposalDto>>;

public sealed class ReturnProposalHandler(IRepository<Proposal> proposals, ProposalAccess access, TimeProvider clock)
    : ICommandHandler<ReturnProposalCommand, Result<ProposalDto>>
{
    public async ValueTask<Result<ProposalDto>> Handle(ReturnProposalCommand command, CancellationToken ct)
    {
        var loaded = await proposals.ModeratedAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProposalDto)!);
        if (string.IsNullOrWhiteSpace(command.Note))
            return Result<ProposalDto>.Invalid(new ValidationError("note", "Say what the author should change."));

        loaded.Value.Return(access.UserId!, command.Note, clock.GetUtcNow());
        await proposals.UpdateAsync(loaded.Value, ct);
        return ProposalDto.From(loaded.Value);
    }
}

public sealed class CancelProposalHandler(IRepository<Proposal> proposals, ProposalAccess access, TimeProvider clock)
    : ICommandHandler<CancelProposalCommand, Result<ProposalDto>>
{
    public async ValueTask<Result<ProposalDto>> Handle(CancelProposalCommand command, CancellationToken ct)
    {
        var loaded = await proposals.ModeratedAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProposalDto)!);

        loaded.Value.Cancel(access.UserId!, command.Note, clock.GetUtcNow());
        await proposals.UpdateAsync(loaded.Value, ct);
        return ProposalDto.From(loaded.Value);
    }
}
