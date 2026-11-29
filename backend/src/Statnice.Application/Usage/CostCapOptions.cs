using System.Globalization;
using Microsoft.Extensions.Options;

namespace Statnice.Application.Usage;

/// <summary>The daily cap on AI cost (F9), in section <c>CostCap</c>.</summary>
public sealed class CostCapOptions
{
    public const string SectionName = "CostCap";

    /// <summary>
    /// What all AI calls of one day (midnight to midnight Europe/Prague) may cost together, in OpenRouter
    /// credits (US dollars). Once the day's total reaches it, questions are refused until midnight.
    /// </summary>
    public decimal DailyLimit { get; set; }
}

/// <summary>Fails startup with a message naming the invalid cost cap setting.</summary>
public sealed class CostCapOptionsValidator : IValidateOptions<CostCapOptions>
{
    public ValidateOptionsResult Validate(string? name, CostCapOptions options) =>
        options.DailyLimit > 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(string.Create(
                CultureInfo.InvariantCulture,
                $"The setting '{CostCapOptions.SectionName}:{nameof(CostCapOptions.DailyLimit)}' must be a positive amount of US dollars, e.g. 1.50."));
}
