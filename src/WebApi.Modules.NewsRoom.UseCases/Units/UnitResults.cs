using Microsoft.Extensions.Logging;
using soft.square.net.Organization.Contracts;

namespace soft.square.net.WebApi.Modules.NewsRoom.UseCases.Units;

/// <summary>Organization's directory as a use case's result: 503 when it cannot answer, 400 for a unit the tenant lacks.</summary>
public static class UnitResults
{
    public static async Task<Result<UnitInfo>> RequireUnitAsync(this IUnitLookup units, Guid unitId, string field, ILogger log,
        CancellationToken ct)
    {
        try
        {
            return await units.FindAsync(unitId, ct) is { } unit
                ? unit
                : Result<UnitInfo>.Invalid(new ValidationError(field, $"The tenant has no Organization unit {UnitPaths.Id(unitId)}."));
        }
        catch (UnitLookupUnavailableException e)
        {
            return Unavailable<UnitInfo>(e, log);
        }
    }

    public static async Task<Result<IReadOnlyList<UnitInfo>>> RequireUnitsAsync(this IUnitLookup units, ILogger log, CancellationToken ct)
    {
        try
        {
            return Result.Success(await units.ListAsync(ct));
        }
        catch (UnitLookupUnavailableException e)
        {
            return Unavailable<IReadOnlyList<UnitInfo>>(e, log);
        }
    }

    private static Result<T> Unavailable<T>(UnitLookupUnavailableException e, ILogger log)
    {
        log.LogWarning(e, "Organization could not be read: {Reason}", e.Message);
        return Result<T>.Unavailable($"The Organization units could not be read ({e.Message}); try again later.");
    }
}
