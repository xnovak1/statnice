namespace Statnice.Api.Endpoints.SystemStatus;

/// <summary>Status shown on the home page.</summary>
/// <param name="ApplicationName">Name of the application.</param>
/// <param name="Database">Whether the database is ready.</param>
/// <param name="Commit">
/// The Git commit the running build was made from (<c>Build:Commit</c>), or <c>unknown</c>; the deploy workflow
/// waits until production reports the commit it deployed.
/// </param>
public sealed record SystemStatusResponse(string ApplicationName, DatabaseStatusResponse Database, string Commit);

/// <param name="State">Whether the database is ready for the app.</param>
/// <param name="PgvectorVersion">Installed pgvector version, when the database is ready.</param>
public sealed record DatabaseStatusResponse(DatabaseStateResponse State, string? PgvectorVersion);

public enum DatabaseStateResponse
{
    Ready,
    MissingPgvector,
    Unavailable,
}
