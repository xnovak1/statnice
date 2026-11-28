using Microsoft.Extensions.Options;
using Npgsql;

namespace Statnice.Infrastructure.Persistence;

/// <summary>Fails startup with a clear message when the connection string is missing or malformed.</summary>
internal sealed class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    private const string Key = $"ConnectionStrings:{DatabaseOptions.ConnectionStringName}";
    private const string EnvironmentVariable = $"ConnectionStrings__{DatabaseOptions.ConnectionStringName}";

    public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            return ValidateOptionsResult.Fail(
                $"The setting '{Key}' is required. Set it in configuration or as the environment variable '{EnvironmentVariable}'.");
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(options.ConnectionString);
            if (string.IsNullOrWhiteSpace(builder.Host))
            {
                return ValidateOptionsResult.Fail($"The setting '{Key}' must specify a Host.");
            }
        }
        catch (ArgumentException exception)
        {
            return ValidateOptionsResult.Fail(
                $"The setting '{Key}' is not a valid PostgreSQL connection string: {exception.Message}");
        }

        return ValidateOptionsResult.Success;
    }
}
