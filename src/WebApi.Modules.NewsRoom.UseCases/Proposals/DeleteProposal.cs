using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>The author throws away a draft.</summary>
public sealed record DeleteProposalCommand(int Id, int Version) : ICommand<Result>;

public sealed class DeleteProposalHandler(IRepository<Proposal> proposals, ProposalAccess access)
    : ICommandHandler<DeleteProposalCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteProposalCommand command, CancellationToken ct)
    {
        var loaded = await proposals.OwnAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map();

        loaded.Value.CheckCanDelete(access.UserId!);
        await proposals.DeleteAsync(loaded.Value, ct);
        return Result.Success();
    }
}
