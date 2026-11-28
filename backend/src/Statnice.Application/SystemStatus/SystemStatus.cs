namespace Statnice.Application.SystemStatus;

/// <summary>What the home page shows about the running system.</summary>
public sealed record SystemStatus(string ApplicationName, DatabaseStatus Database);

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
