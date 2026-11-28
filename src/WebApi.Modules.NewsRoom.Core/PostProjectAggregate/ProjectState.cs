namespace soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;

/// <summary>
/// A post project's life, from approval to publication:
/// <code>
/// Approved → InProduction | NeedsModeration
/// InProduction → ReadyForDesk | NeedsModeration
/// ReadyForDesk → InProduction | Scheduled | Published | NeedsModeration
/// Scheduled → Published | NeedsModeration
/// NeedsModeration → Approved (a moderator's fix)
/// any state before Published → Killed
/// </code>
/// NeedsModeration is reached from the later states when the categories check runs again (a category or unit change in
/// Content). Published and Killed are final.
/// </summary>
public enum ProjectState
{
    Approved = 0,
    InProduction = 1,
    NeedsModeration = 2,
    ReadyForDesk = 3,
    Scheduled = 4,
    Published = 5,
    Killed = 6
}
