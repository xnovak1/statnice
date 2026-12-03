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

    /// <summary>How long a worker holds a claimed job; it renews the lease while the job runs. A job whose worker died is claimable again after it.</summary>
    public int LeaseMinutes { get; set; }

    /// <summary>How many times a job is tried in all before its document ends failed.</summary>
    public int MaxAttempts { get; set; }

    public TimeSpan PollInterval => TimeSpan.FromSeconds(PollIntervalSeconds);

    public TimeSpan Lease => TimeSpan.FromMinutes(LeaseMinutes);
}

/// <summary>Fails startup with a message naming the invalid processing setting.</summary>
public sealed class ProcessingOptionsValidator : IValidateOptions<ProcessingOptions>
{
    /// <summary>More parallel jobs than this would starve the chatbot on a small VPS.</summary>
    public const int MaxConcurrency = 16;

    /// <summary>An hour; an idle worker should notice jobs queued by another process well before that.</summary>
    public const int MaxPollIntervalSeconds = 3600;

    /// <summary>A day; no document takes that long to process.</summary>
    public const int MaxLeaseMinutes = 1440;

    /// <summary>With back-off doubling each time, more attempts than this would wait for days.</summary>
    public const int MaxMaxAttempts = 10;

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

        if (options.LeaseMinutes is <= 0 or > MaxLeaseMinutes)
        {
            failures.Add($"The setting '{ProcessingOptions.SectionName}:{nameof(ProcessingOptions.LeaseMinutes)}' must be between 1 and {MaxLeaseMinutes} minutes.");
        }

        if (options.MaxAttempts is <= 0 or > MaxMaxAttempts)
        {
            failures.Add($"The setting '{ProcessingOptions.SectionName}:{nameof(ProcessingOptions.MaxAttempts)}' must be between 1 and {MaxMaxAttempts}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
