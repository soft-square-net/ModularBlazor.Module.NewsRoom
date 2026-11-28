using Microsoft.Extensions.Options;
using soft.square.net.Organization.Contracts;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>One proposal, for its author or a moderator of its unit.</summary>
public sealed record GetProposalQuery(int Id) : IQuery<Result<ProposalDto>>;

/// <summary>One page of the caller's own proposals, newest first, optionally in one state.</summary>
public sealed record ListMyProposalsQuery(string? State = null, int Page = 1, int PageSize = 20) : IQuery<Result<ProposalPage>>;

/// <summary>
/// One page of the moderation queue, oldest first: the proposals (submitted ones unless another state is asked) of the
/// units the caller moderates, optionally narrowed to a unit and the units below it. With <c>RecentFirst</c> the last
/// changed come first instead (a board's columns of decided proposals).
/// </summary>
public sealed record ListProposalQueueQuery(string? State = null, Guid? UnitId = null, int Page = 1, int PageSize = 20,
    bool RecentFirst = false) : IQuery<Result<ProposalPage>>;

public sealed class GetProposalHandler(IReadRepository<Proposal> proposals, ProposalAccess access)
    : IQueryHandler<GetProposalQuery, Result<ProposalDto>>
{
    public async ValueTask<Result<ProposalDto>> Handle(GetProposalQuery query, CancellationToken ct) =>
        await proposals.FirstOrDefaultAsync(new ProposalByIdSpec(query.Id), ct) is { } proposal && await access.CanSeeAsync(proposal, ct)
            ? ProposalDto.From(proposal)
            : Result<ProposalDto>.NotFound(ProposalResults.NotFoundMessage(query.Id));
}

public sealed class ListMyProposalsHandler(IReadRepository<Proposal> proposals, ProposalAccess access, IOptions<NewsRoomOptions> options)
    : IQueryHandler<ListMyProposalsQuery, Result<ProposalPage>>
{
    public async ValueTask<Result<ProposalPage>> Handle(ListMyProposalsQuery query, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<ProposalPage>.Unauthorized("Sign in first.");
        var paging = ProposalResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<ProposalPage>();
        var state = ProposalStates.Parse(query.State);
        if (!state.IsSuccess) return state.Map(_ => default(ProposalPage)!);

        var spec = new MyProposalsSpec(me, state.Value, query.Page, query.PageSize);
        var items = await proposals.ListAsync(spec, ct);
        var total = await proposals.CountAsync(spec, ct); // counts without the paging
        return new ProposalPage([.. items.Select(ProposalSummaryDto.From)], query.Page, query.PageSize, total);
    }
}

public sealed class ListProposalQueueHandler(IReadRepository<Proposal> proposals, ProposalAccess access, IOptions<NewsRoomOptions> options)
    : IQueryHandler<ListProposalQueueQuery, Result<ProposalPage>>
{
    public async ValueTask<Result<ProposalPage>> Handle(ListProposalQueueQuery query, CancellationToken ct)
    {
        if (access.UserId is null) return Result<ProposalPage>.Unauthorized("Sign in first.");
        var paging = ProposalResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<ProposalPage>();
        var parsed = ProposalStates.Parse(query.State);
        if (!parsed.IsSuccess) return parsed.Map(_ => default(ProposalPage)!);
        var state = parsed.Value ?? ProposalState.Submitted;
        if (state == ProposalState.Draft)
            return Result<ProposalPage>.Invalid(new ValidationError("state", "A draft is only its author's; the queue never lists drafts."));

        var allowed = await access.UnitIdsAsync(NewsRoomPermissions.Moderate, ct);
        var spec = new ProposalQueueSpec(state, allowed, query.UnitId is { } unit ? UnitPaths.Id(unit) : null, query.Page, query.PageSize,
            query.RecentFirst);
        var items = await proposals.ListAsync(spec, ct);
        var total = await proposals.CountAsync(spec, ct);
        return new ProposalPage([.. items.Select(ProposalSummaryDto.From)], query.Page, query.PageSize, total);
    }
}

/// <summary>The state filter of the lists: a state's name, any case; none: no filter.</summary>
public static class ProposalStates
{
    public static Result<ProposalState?> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Result<ProposalState?>.Success(null);
        var name = Enum.GetNames<ProposalState>().FirstOrDefault(n => n.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is null
            ? Result<ProposalState?>.Invalid(new ValidationError("state", $"A state is one of: {string.Join(", ", Enum.GetNames<ProposalState>())}."))
            : Result<ProposalState?>.Success(Enum.Parse<ProposalState>(name));
    }
}
