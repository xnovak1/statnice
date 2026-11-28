using Testcontainers.PostgreSql;

namespace Statnice.Api.Tests;

/// <summary>One pgvector Postgres container shared by all API tests in the assembly.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    /// <summary>Keep in sync with the image in <c>Statnice.AppHost</c> and <c>deploy/</c>.</summary>
    public const string Image = "pgvector/pgvector:0.8.7-pg17";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
