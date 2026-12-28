namespace SagraFacile.Infrastructure.Tests;

/// <summary>
/// Runs only when SAGRAFACILE_TEST_POSTGRES holds a PostgreSQL connection string.
/// Each test creates and drops its own database, so the user must be allowed to create databases.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "SAGRAFACILE_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"{ConnectionVariable} is not set.";
    }
}
