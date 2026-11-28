namespace Statnice.Infrastructure.Persistence;

/// <summary>Database settings. The connection string comes from <c>ConnectionStrings:statnice</c>.</summary>
public sealed class DatabaseOptions
{
    /// <summary>Name of the connection string; Aspire injects it as <c>ConnectionStrings__statnice</c>.</summary>
    public const string ConnectionStringName = "statnice";

    public string? ConnectionString { get; set; }
}
