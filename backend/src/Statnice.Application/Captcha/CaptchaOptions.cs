using Microsoft.Extensions.Options;

namespace Statnice.Application.Captcha;

/// <summary>The CAPTCHA's proof-of-work challenges (L2, ADR-0008), in section <c>Captcha</c>.</summary>
public sealed class CaptchaOptions
{
    public const string SectionName = "Captcha";

    /// <summary>The shortest signing key accepted, in characters.</summary>
    public const int MinHmacKeyLength = 32;

    /// <summary>The secret that signs challenges (HMAC-SHA256), so a bot cannot make up an easy one.</summary>
    public string? HmacKey { get; set; }

    /// <summary>
    /// The difficulty: the secret number of a challenge is between 0 and this, so solving it takes up to this many
    /// SHA-256 hashes (half on average).
    /// </summary>
    public int MaxNumber { get; set; } = 100_000;

    /// <summary>The hardest difficulty accepted; far beyond it, phones would take minutes per question.</summary>
    public const int HighestMaxNumber = 100_000_000;

    /// <summary>How long a challenge can be solved and used, in minutes, from when it was issued.</summary>
    public int ChallengeLifetimeMinutes { get; set; } = 10;

    public TimeSpan ChallengeLifetime => TimeSpan.FromMinutes(ChallengeLifetimeMinutes);
}

/// <summary>Fails startup with a message naming the missing or invalid CAPTCHA setting.</summary>
public sealed class CaptchaOptionsValidator : IValidateOptions<CaptchaOptions>
{
    public ValidateOptionsResult Validate(string? name, CaptchaOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.HmacKey))
        {
            return ValidateOptionsResult.Fail(
                $"The setting '{CaptchaOptions.SectionName}:{nameof(CaptchaOptions.HmacKey)}' is required: a random secret of at least {CaptchaOptions.MinHmacKeyLength} characters.");
        }

        if (options.HmacKey.Length < CaptchaOptions.MinHmacKeyLength)
        {
            return ValidateOptionsResult.Fail(
                $"The setting '{CaptchaOptions.SectionName}:{nameof(CaptchaOptions.HmacKey)}' must be at least {CaptchaOptions.MinHmacKeyLength} characters long.");
        }

        if (options.MaxNumber is < 1 or > CaptchaOptions.HighestMaxNumber)
        {
            return ValidateOptionsResult.Fail(
                $"The setting '{CaptchaOptions.SectionName}:{nameof(CaptchaOptions.MaxNumber)}' must be between 1 and {CaptchaOptions.HighestMaxNumber}.");
        }

        return options.ChallengeLifetimeMinutes < 1
            ? ValidateOptionsResult.Fail(
                $"The setting '{CaptchaOptions.SectionName}:{nameof(CaptchaOptions.ChallengeLifetimeMinutes)}' must be a positive number of minutes.")
            : ValidateOptionsResult.Success;
    }
}
