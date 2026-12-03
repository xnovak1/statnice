namespace Statnice.Application.SystemStatus;

/// <summary>
/// Facts about the build that is running, set by the image (<c>Build__Commit</c> from a build argument in
/// <c>backend/Dockerfile</c>). Optional: a local run has none and reports <see cref="UnknownCommit"/>.
/// </summary>
public sealed class BuildOptions
{
    public const string SectionName = "Build";

    public const string UnknownCommit = "unknown";

    /// <summary>The Git commit the running code was built from; the deploy workflow waits for it.</summary>
    public string? Commit { get; set; }
}
