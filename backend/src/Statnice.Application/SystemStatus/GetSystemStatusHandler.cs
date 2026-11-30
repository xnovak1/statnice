using Microsoft.Extensions.Options;

namespace Statnice.Application.SystemStatus;

/// <summary>Use case: report the application name, the commit it was built from and whether the database is ready.</summary>
public sealed class GetSystemStatusHandler(IDatabaseProbe databaseProbe, IOptions<BuildOptions> buildOptions)
{
    public const string ApplicationName = "Statnice";

    public async Task<SystemStatus> HandleAsync(CancellationToken cancellationToken)
    {
        var commit = buildOptions.Value.Commit;
        return new SystemStatus(
            ApplicationName,
            string.IsNullOrWhiteSpace(commit) ? BuildOptions.UnknownCommit : commit.Trim(),
            await GetDatabaseStatusAsync(cancellationToken));
    }

    private async Task<DatabaseStatus> GetDatabaseStatusAsync(CancellationToken cancellationToken)
    {
        string? pgvectorVersion;
        try
        {
            pgvectorVersion = await databaseProbe.GetPgvectorVersionAsync(cancellationToken);
        }
#pragma warning disable CA1031 // Any failure to reach the database is reported, not thrown.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return new DatabaseStatus(DatabaseState.Unavailable, null);
        }

        return pgvectorVersion is null
            ? new DatabaseStatus(DatabaseState.MissingPgvector, null)
            : new DatabaseStatus(DatabaseState.Ready, pgvectorVersion);
    }
}
