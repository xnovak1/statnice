using System.Net;
using System.Net.Http.Json;

namespace Statnice.Api.Tests;

public sealed class SystemStatusEndpointTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Reports_the_database_as_ready_after_migrations_enable_pgvector()
    {
        await using var factory = new ApiFactory(postgres);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/status", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<StatusBody>(TestContext.Current.CancellationToken);
        Assert.NotNull(body);
        Assert.Equal("Statnice", body.ApplicationName);
        Assert.Equal("ready", body.Database.State);
        Assert.Equal("0.8.7", body.Database.PgvectorVersion);
    }

    private sealed record StatusBody(string ApplicationName, DatabaseBody Database);

    private sealed record DatabaseBody(string State, string? PgvectorVersion);
}
