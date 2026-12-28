using Microsoft.EntityFrameworkCore;
using Npgsql;
using SagraFacile.Infrastructure.Data;

namespace SagraFacile.Infrastructure.Tests;

/// <summary>A uniquely named PostgreSQL database, dropped on disposal. Callers apply the migrations.</summary>
public sealed class PostgresTestDatabase : IDbContextFactory<ApplicationDbContext>, IAsyncDisposable
{
    private readonly string _connectionString = new NpgsqlConnectionStringBuilder(
        Environment.GetEnvironmentVariable(PostgresFactAttribute.ConnectionVariable))
    {
        Database = $"sagrafacile_test_{Guid.NewGuid():N}"
    }.ConnectionString;

    public ApplicationDbContext CreateDbContext()
        => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(_connectionString).Options);

    public async ValueTask DisposeAsync()
    {
        await using var db = CreateDbContext();
        await db.Database.EnsureDeletedAsync();
    }
}
