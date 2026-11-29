using Microsoft.Extensions.Options;

namespace Statnice.Api.RateLimiting;

/// <summary>How many questions one client address may ask per window (section <c>QuestionRateLimit</c>, F9).</summary>
public sealed class QuestionRateLimitOptions
{
    public const string SectionName = "QuestionRateLimit";

    /// <summary>The questions allowed in one window.</summary>
    public int PermitLimit { get; set; }

    /// <summary>The length of a window, in minutes; it starts with the first question after the last one ended.</summary>
    public int WindowMinutes { get; set; }

    public TimeSpan Window => TimeSpan.FromMinutes(WindowMinutes);
}

/// <summary>Fails startup with a message naming the invalid rate-limit setting.</summary>
public sealed class QuestionRateLimitOptionsValidator : IValidateOptions<QuestionRateLimitOptions>
{
    public ValidateOptionsResult Validate(string? name, QuestionRateLimitOptions options)
    {
        if (options.PermitLimit < 1)
        {
            return ValidateOptionsResult.Fail(
                $"The setting '{QuestionRateLimitOptions.SectionName}:{nameof(QuestionRateLimitOptions.PermitLimit)}' must be a positive number of questions.");
        }

        return options.WindowMinutes < 1
            ? ValidateOptionsResult.Fail(
                $"The setting '{QuestionRateLimitOptions.SectionName}:{nameof(QuestionRateLimitOptions.WindowMinutes)}' must be a positive number of minutes.")
            : ValidateOptionsResult.Success;
    }
}
