using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data;
using soft.square.net.WebApi.Modules.NewsRoom.Testing;

namespace soft.square.net.WebApi.Modules.NewsRoom.IntegrationTests.Data;

/// <summary>
/// One in-memory SQLite database with the module's model (EnsureCreated, not the per-provider migrations: those run on
/// the real engines in the migration tests). Each <see cref="For"/> call is a new context, as a new request would get,
/// for the given tenant.
/// </summary>
public sealed class NewsRoomDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public NewsRoomDatabase()
    {
        _connection.Open();
        using var context = For("acme");
        context.Database.EnsureCreated();
    }

    public NewsRoomDbContext For(string? tenantId) =>
        NewsRoomContexts.Create(new DbContextOptionsBuilder<NewsRoomDbContext>().UseSqlite(_connection), tenantId);

    public void Dispose() => _connection.Dispose();
}
