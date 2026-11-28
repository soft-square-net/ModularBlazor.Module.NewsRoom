using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Forms;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>
/// The author sends a draft or a returned proposal to moderation. Its values must pass DynamicFields' check against the
/// newest published <c>proposal.default</c>: 422 with the problems when they do not, 409 when the tenant has no such
/// form, 503 when DynamicFields cannot answer. Nothing passes unchecked.
/// </summary>
public sealed record SubmitProposalCommand(int Id, int Version) : ICommand<Result<ProposalDto>>;

public sealed class SubmitProposalHandler(IRepository<Proposal> proposals, ProposalAccess access, IProposalForm form, TimeProvider clock,
    ILogger<SubmitProposalHandler> log) : ICommandHandler<SubmitProposalCommand, Result<ProposalDto>>
{
    public const string NotPublishedMessage =
        $"This tenant has no published DynamicFields field '{Proposal.FormKey}', which is the proposal form: create it in the " +
        "DynamicFields field builder and publish it, then submit again.";

    public const string TitlePath = "/content/" + Proposal.TitleKey;

    public async ValueTask<Result<ProposalDto>> Handle(SubmitProposalCommand command, CancellationToken ct)
    {
        var loaded = await proposals.OwnAsync(access, command.Id, command.Version, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(ProposalDto)!);
        var proposal = loaded.Value;

        var allowed = await access.RequireAsync(NewsRoomPermissions.Propose, proposal.UnitId, proposal.UnitPath, ct);
        if (!allowed.IsSuccess) return allowed.As<ProposalDto>();
        // Before DynamicFields is asked: an action the state refuses anyway needs no check.
        if (!proposal.IsEditable)
            return Result<ProposalDto>.Conflict($"A proposal can be submitted while it is a draft or returned; this one is {proposal.State}.");

        FormCheck check;
        try
        {
            check = await form.CheckAsync(ProposalDto.From(proposal).Values, ct);
        }
        catch (ProposalFormUnavailableException e)
        {
            log.LogWarning(e, "Proposal {Id} was not submitted: DynamicFields could not check it ({Reason})", proposal.Id, e.Message);
            return Result<ProposalDto>.Unavailable($"DynamicFields could not check the proposal ({e.Message}); try again later.");
        }

        switch (check)
        {
            case FormCheck.NotPublished:
                return Result<ProposalDto>.Conflict(NotPublishedMessage);
            case FormCheck.Invalid invalid:
                return ProblemErrors.Invalid<ProposalDto>(invalid.Problems);
            case FormCheck.Valid valid:
                // NewsRoom's own rule, whatever the tenant's version of the form says: lists, events and posts need a title.
                if (proposal.Title is null)
                    return ProblemErrors.Invalid<ProposalDto>([new ProposalProblem(TitlePath, "A proposal needs a title.")]);
                proposal.Submit(access.UserId!, valid.Version, clock.GetUtcNow());
                await proposals.UpdateAsync(proposal, ct); // the event goes to the outbox in this save
                return ProposalDto.From(proposal);
            default:
                throw new InvalidOperationException($"Unknown form check {check.GetType().Name}.");
        }
    }
}
