using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Proposals;

/// <summary>Loading a proposal to change it: whose it is, and the version the caller read.</summary>
public static class ProposalLoading
{
    /// <summary>
    /// The caller's own proposal at <paramref name="version"/>: 404 when it does not exist or the caller may not see it,
    /// 403 when they see it but are not its author, 409 when it changed since.
    /// </summary>
    public static async Task<Result<Proposal>> OwnAsync(this IRepository<Proposal> proposals, ProposalAccess access, int id,
        int version, CancellationToken ct)
    {
        if (access.UserId is not { } me) return Result<Proposal>.Unauthorized("Sign in first.");
        var proposal = await proposals.FirstOrDefaultAsync(new ProposalByIdSpec(id), ct);
        if (proposal is null || !await access.CanSeeAsync(proposal, ct)) return Result<Proposal>.NotFound(ProposalResults.NotFoundMessage(id));
        if (proposal.AuthorId != me) return Result<Proposal>.Forbidden("Only the proposal's author can do this.");
        return proposal.Version == version
            ? proposal
            : Result<Proposal>.Conflict(ProposalResults.StaleMessage(id, proposal.Version, version));
    }

    /// <summary>
    /// A proposal the caller moderates, at <paramref name="version"/>: 404 when it does not exist or the caller may not see
    /// it, 403 without <see cref="NewsRoomPermissions.Moderate"/> on its unit or a parent, 409 when it changed since.
    /// </summary>
    public static async Task<Result<Proposal>> ModeratedAsync(this IRepository<Proposal> proposals, ProposalAccess access, int id,
        int version, CancellationToken ct)
    {
        if (access.UserId is null) return Result<Proposal>.Unauthorized("Sign in first.");
        var proposal = await proposals.FirstOrDefaultAsync(new ProposalByIdSpec(id), ct);
        if (proposal is null || !await access.CanSeeAsync(proposal, ct)) return Result<Proposal>.NotFound(ProposalResults.NotFoundMessage(id));
        var allowed = await access.RequireAsync(NewsRoomPermissions.Moderate, proposal.UnitId, proposal.UnitPath, ct);
        if (!allowed.IsSuccess) return allowed.As<Proposal>();
        return proposal.Version == version
            ? proposal
            : Result<Proposal>.Conflict(ProposalResults.StaleMessage(id, proposal.Version, version));
    }
}
