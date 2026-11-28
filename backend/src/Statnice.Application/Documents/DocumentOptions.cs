using Microsoft.Extensions.Options;

namespace Statnice.Application.Documents;

/// <summary>How uploads are split into chunks (section <c>Chunking</c>); measured in tokens.</summary>
public sealed class ChunkingOptions
{
    public const string SectionName = "Chunking";

    public int Length { get; set; }

    public int Overlap { get; set; }
}

/// <summary>Limits on uploaded files (section <c>Uploads</c>).</summary>
public sealed class UploadOptions
{
    public const string SectionName = "Uploads";

    public int MaxFileSizeMegabytes { get; set; }

    public long MaxFileSizeBytes => MaxFileSizeMegabytes * 1024L * 1024L;
}

/// <summary>Fails startup with a message naming the invalid chunking setting.</summary>
public sealed class ChunkingOptionsValidator : IValidateOptions<ChunkingOptions>
{
    /// <summary>Embedding models accept about 8 000 tokens per input.</summary>
    public const int MaxLength = 8000;

    public ValidateOptionsResult Validate(string? name, ChunkingOptions options)
    {
        var failures = new List<string>();
        if (options.Length is <= 0 or > MaxLength)
        {
            failures.Add($"The setting '{ChunkingOptions.SectionName}:{nameof(ChunkingOptions.Length)}' must be between 1 and {MaxLength} tokens.");
        }

        if (options.Overlap < 0 || options.Overlap >= options.Length)
        {
            failures.Add($"The setting '{ChunkingOptions.SectionName}:{nameof(ChunkingOptions.Overlap)}' must be at least 0 and less than '{ChunkingOptions.SectionName}:{nameof(ChunkingOptions.Length)}'.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>Fails startup with a message naming the invalid upload setting.</summary>
public sealed class UploadOptionsValidator : IValidateOptions<UploadOptions>
{
    public ValidateOptionsResult Validate(string? name, UploadOptions options) =>
        options.MaxFileSizeMegabytes > 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"The setting '{UploadOptions.SectionName}:{nameof(UploadOptions.MaxFileSizeMegabytes)}' must be a positive number of megabytes.");
}
