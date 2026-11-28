using Microsoft.Extensions.Options;

namespace Statnice.Infrastructure.Documents;

/// <summary>Where document files are kept (section <c>Storage</c>): a Docker volume in production.</summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    public string? Path { get; set; }
}

internal sealed class StorageOptionsValidator : IValidateOptions<StorageOptions>
{
    private const string Key = $"{StorageOptions.SectionName}:{nameof(StorageOptions.Path)}";

    public ValidateOptionsResult Validate(string? name, StorageOptions options) =>
        string.IsNullOrWhiteSpace(options.Path)
            ? ValidateOptionsResult.Fail(
                $"The setting '{Key}' is required. Set it in configuration or as the environment variable '{Key.Replace(":", "__", StringComparison.Ordinal)}'.")
            : ValidateOptionsResult.Success;
}
