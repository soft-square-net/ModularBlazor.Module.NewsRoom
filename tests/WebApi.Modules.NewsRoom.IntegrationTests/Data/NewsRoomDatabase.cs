using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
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
        NewsRoomContexts.Create(new DbContextOptionsBuilder<NewsRoomDbContext>().UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, SortableTimes>(), tenantId);

    public void Dispose() => _connection.Dispose();

    /// <summary>
    /// SQLite cannot order by a DateTimeOffset, so here they are stored as numbers that sort the same (the tests use UTC).
    /// The real column types are the migration tests'.
    /// </summary>
    private sealed class SortableTimes(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
                if (property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?))
                    property.SetValueConverter(new DateTimeOffsetToBinaryConverter());
        }
    }
}
