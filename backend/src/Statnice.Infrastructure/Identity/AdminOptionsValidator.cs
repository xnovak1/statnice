using Microsoft.Extensions.Options;

namespace Statnice.Infrastructure.Identity;

/// <summary>Fails startup with a message naming the missing or invalid admin setting.</summary>
internal sealed class AdminOptionsValidator : IValidateOptions<AdminOptions>
{
    private const string UserNameKey = $"{AdminOptions.SectionName}:{nameof(AdminOptions.UserName)}";
    private const string PasswordKey = $"{AdminOptions.SectionName}:{nameof(AdminOptions.Password)}";

    public ValidateOptionsResult Validate(string? name, AdminOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.UserName))
        {
            failures.Add(Required(UserNameKey));
        }

        if (string.IsNullOrEmpty(options.Password))
        {
            failures.Add(Required(PasswordKey));
        }
        else if (options.Password.Length < AdminOptions.MinimumPasswordLength)
        {
            failures.Add($"The setting '{PasswordKey}' must be at least {AdminOptions.MinimumPasswordLength} characters long.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static string Required(string key) =>
        $"The setting '{key}' is required. Set it in configuration or as the environment variable '{key.Replace(":", "__", StringComparison.Ordinal)}'.";
}
