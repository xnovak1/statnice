using Microsoft.Extensions.Options;

namespace Statnice.Infrastructure.Documents;

/// <summary>Gotenberg, which converts Word files to PDF with LibreOffice, in section <c>Gotenberg</c>.</summary>
public sealed class GotenbergOptions
{
    public const string SectionName = "Gotenberg";

    /// <summary>Gotenberg's address on the internal network, e.g. <c>http://gotenberg:3000</c>.</summary>
    public Uri? BaseUrl { get; set; }
}

internal sealed class GotenbergOptionsValidator : IValidateOptions<GotenbergOptions>
{
    public ValidateOptionsResult Validate(string? name, GotenbergOptions options)
    {
        const string key = $"{GotenbergOptions.SectionName}:{nameof(GotenbergOptions.BaseUrl)}";
        return options.BaseUrl switch
        {
            null => ValidateOptionsResult.Fail(
                $"The setting '{key}' is required. Set it in configuration or as the environment variable '{GotenbergOptions.SectionName}__{nameof(GotenbergOptions.BaseUrl)}'."),
            { IsAbsoluteUri: false } or { Scheme: not ("http" or "https") } => ValidateOptionsResult.Fail(
                $"The setting '{key}' must be an absolute http or https URL."),
            _ => ValidateOptionsResult.Success,
        };
    }
}
