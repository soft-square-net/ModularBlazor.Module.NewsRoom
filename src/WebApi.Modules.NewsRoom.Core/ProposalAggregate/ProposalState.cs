namespace soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

/// <summary>
/// A proposal's life: <c>Draft → Submitted → Approved | Cancelled | Returned</c>, and <c>Returned → Submitted</c>.
/// Approved and Cancelled are final. The author works in Draft and Returned; only a moderator moves it out of Submitted.
/// </summary>
public enum ProposalState
{
    Draft = 0,
    Submitted = 1,
    Returned = 2,
    Approved = 3,
    Cancelled = 4
}
