namespace Statnice.Api.Endpoints.SystemStatus;

/// <summary>Status shown on the home page.</summary>
public sealed record SystemStatusResponse(string ApplicationName, DatabaseStatusResponse Database);

/// <param name="State">Whether the database is ready for the app.</param>
/// <param name="PgvectorVersion">Installed pgvector version, when the database is ready.</param>
public sealed record DatabaseStatusResponse(DatabaseStateResponse State, string? PgvectorVersion);

public enum DatabaseStateResponse
{
    Ready,
    MissingPgvector,
    Unavailable,
}
