using Npgsql;
using Testcontainers.PostgreSql;

namespace Statnice.Api.Tests;

/// <summary>One pgvector Postgres container shared by all API tests in the assembly.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    /// <summary>Keep in sync with the image in <c>Statnice.AppHost</c>.</summary>
    public const string Image = "pgvector/pgvector:0.8.7-pg17";

    /// <summary>
    /// Every test's app has a database and a connection pool of its own, and tests run in parallel, so the
    /// default of 100 connections runs out ("too many clients already").
    /// </summary>
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image)
        .WithCommand("-c", "max_connections=500")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>
    /// A connection string to a new database of its own (the API's migrations create it), so that state
    /// such as an account locked out by failed log-ins does not leak into other tests.
    /// </summary>
    public string CreateIsolatedConnectionString() =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = $"test_{Guid.NewGuid():N}" }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
