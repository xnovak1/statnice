using Microsoft.Extensions.Options;
using Statnice.Application.SystemStatus;

namespace Statnice.Application.Tests.SystemStatus;

public sealed class GetSystemStatusTests
{
    [Fact]
    public async Task Reports_the_database_as_ready_with_its_pgvector_version()
    {
        var handler = new GetSystemStatusHandler(new FakeDatabaseProbe(() => "0.8.1"), NoBuild);

        var status = await handler.HandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new DatabaseStatus(DatabaseState.Ready, "0.8.1"), status.Database);
    }

    [Fact]
    public async Task Reports_the_database_as_missing_pgvector_when_the_extension_is_not_installed()
    {
        var handler = new GetSystemStatusHandler(new FakeDatabaseProbe(() => null), NoBuild);

        var status = await handler.HandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new DatabaseStatus(DatabaseState.MissingPgvector, null), status.Database);
    }

    [Fact]
    public async Task Reports_the_database_as_unavailable_when_it_cannot_be_reached()
    {
        var handler = new GetSystemStatusHandler(
            new FakeDatabaseProbe(() => throw new InvalidOperationException("connection refused")), NoBuild);

        var status = await handler.HandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new DatabaseStatus(DatabaseState.Unavailable, null), status.Database);
    }

    [Fact]
    public async Task Names_the_application()
    {
        var handler = new GetSystemStatusHandler(new FakeDatabaseProbe(() => "0.8.1"), NoBuild);

        var status = await handler.HandleAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Statnice", status.ApplicationName);
    }

    private static readonly IOptions<BuildOptions> NoBuild = Options.Create(new BuildOptions());

    private sealed class FakeDatabaseProbe(Func<string?> pgvectorVersion) : IDatabaseProbe
    {
        public Task<string?> GetPgvectorVersionAsync(CancellationToken cancellationToken) =>
            Task.FromResult(pgvectorVersion());
    }
}
