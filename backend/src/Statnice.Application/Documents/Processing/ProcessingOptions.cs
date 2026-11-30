using Microsoft.Extensions.Options;

namespace Statnice.Application.Documents.Processing;

/// <summary>How the background worker runs processing jobs (section <c>Processing</c>, L3).</summary>
public sealed class ProcessingOptions
{
    public const string SectionName = "Processing";

    /// <summary>How often an idle worker looks for jobs; an upload in this process wakes it at once anyway.</summary>
    public int PollIntervalSeconds { get; set; }

    /// <summary>How many jobs run at the same time, so processing does not starve the chatbot.</summary>
    public int Concurrency { get; set; }

    public TimeSpan PollInterval => TimeSpan.FromSeconds(PollIntervalSeconds);
}

/// <summary>Fails startup with a message naming the invalid processing setting.</summary>
public sealed class ProcessingOptionsValidator : IValidateOptions<ProcessingOptions>
{
    /// <summary>More parallel jobs than this would starve the chatbot on a small VPS.</summary>
    public const int MaxConcurrency = 16;

    /// <summary>An hour; an idle worker should notice jobs queued by another process well before that.</summary>
    public const int MaxPollIntervalSeconds = 3600;

    public ValidateOptionsResult Validate(string? name, ProcessingOptions options)
    {
        var failures = new List<string>();
        if (options.PollIntervalSeconds is <= 0 or > MaxPollIntervalSeconds)
        {
            failures.Add($"The setting '{ProcessingOptions.SectionName}:{nameof(ProcessingOptions.PollIntervalSeconds)}' must be between 1 and {MaxPollIntervalSeconds} seconds.");
        }

        if (options.Concurrency is <= 0 or > MaxConcurrency)
        {
            failures.Add($"The setting '{ProcessingOptions.SectionName}:{nameof(ProcessingOptions.Concurrency)}' must be between 1 and {MaxConcurrency}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
