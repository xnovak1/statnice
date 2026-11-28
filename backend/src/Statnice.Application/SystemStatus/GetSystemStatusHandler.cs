namespace Statnice.Application.SystemStatus;

/// <summary>Use case: report the application name and whether the database is ready.</summary>
public sealed class GetSystemStatusHandler(IDatabaseProbe databaseProbe)
{
    public const string ApplicationName = "Statnice-broken";

    public async Task<SystemStatus> HandleAsync(CancellationToken cancellationToken)
    {
        return new SystemStatus(ApplicationName, await GetDatabaseStatusAsync(cancellationToken));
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
