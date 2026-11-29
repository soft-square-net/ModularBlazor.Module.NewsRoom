using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.UseCases.Projects;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;

/// <summary><see cref="IProjectSaves"/> on the request's DbContext (the one the repositories use).</summary>
public sealed class ProjectSaves(NewsRoomDbContext db) : IProjectSaves
{
    public async Task<bool> TrySaveAsync(PostProject project, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The failed save has already added the events' outbox rows: dropping everything tracked drops them too.
            db.ChangeTracker.Clear();
            return false;
        }
        catch (DbUpdateException)
        {
            var (id, key) = (project.Id, project.PostKey);
            db.ChangeTracker.Clear();
            // Another project took the post between the check and the save: the unique key refused this one.
            if (key is not null && await db.Projects.AsNoTracking().AnyAsync(p => p.PostKey == key && p.Id != id, ct))
                return false;
            throw;
        }
    }
}
