namespace Statnice.Application.SystemStatus;

/// <summary>What the home page shows about the running system.</summary>
/// <param name="ApplicationName">Name of the application.</param>
/// <param name="Commit">The Git commit the running build was made from, or <c>unknown</c>.</param>
/// <param name="Database">Whether the database is ready.</param>
public sealed record SystemStatus(string ApplicationName, string Commit, DatabaseStatus Database);

public sealed record DatabaseStatus(DatabaseState State, string? PgvectorVersion);

public enum DatabaseState
{
    /// <summary>Reachable and the pgvector extension is installed.</summary>
    Ready,

    /// <summary>Reachable, but the pgvector extension is not installed (migrations not applied).</summary>
    MissingPgvector,

    /// <summary>Cannot be reached.</summary>
    Unavailable,
}
