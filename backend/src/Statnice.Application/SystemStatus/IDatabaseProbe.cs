namespace Statnice.Application.SystemStatus;

/// <summary>Port: checks that the database is reachable and has the pgvector extension.</summary>
public interface IDatabaseProbe
{
    /// <summary>
    /// Returns the installed pgvector version, or <c>null</c> when the extension is not installed.
    /// Throws when the database cannot be reached.
    /// </summary>
    Task<string?> GetPgvectorVersionAsync(CancellationToken cancellationToken);
}
