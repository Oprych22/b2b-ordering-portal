using LoveB2B.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LoveB2B.Tests.Import;

/// <summary>One Postgres container; each test gets its own freshly migrated database.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17").Build();

    public async Task<LoveB2BDbContext> NewDatabaseAsync()
    {
        var cs = new NpgsqlConnectionStringBuilder(_db.GetConnectionString()) { Database = $"t{Guid.NewGuid():N}" };
        var context = new LoveB2BDbContext(new DbContextOptionsBuilder<LoveB2BDbContext>().UseNpgsql(cs.ConnectionString).Options);
        await context.Database.MigrateAsync();
        return context;
    }

    public Task InitializeAsync() => _db.StartAsync();
    public Task DisposeAsync() => _db.DisposeAsync().AsTask();
}
