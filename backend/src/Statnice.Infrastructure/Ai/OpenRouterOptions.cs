using Microsoft.Extensions.Options;

namespace Statnice.Infrastructure.Ai;

/// <summary>OpenRouter, the single AI provider (ADR-0001), in section <c>OpenRouter</c>.</summary>
public sealed class OpenRouterOptions
{
    public const string SectionName = "OpenRouter";

    public static readonly Uri DefaultBaseUrl = new("https://openrouter.ai/api/v1");

    public string? ApiKey { get; set; }

    /// <summary>The OpenRouter model id used for embeddings, e.g. <c>openai/text-embedding-3-small</c>.</summary>
    public string? EmbeddingModel { get; set; }

    /// <summary>The OpenRouter model id that answers questions, e.g. <c>openai/gpt-4.1-mini</c>.</summary>
    public string? ChatModel { get; set; }

    /// <summary>OpenRouter's OpenAI-compatible API.</summary>
    public Uri BaseUrl { get; set; } = DefaultBaseUrl;
}

internal sealed class OpenRouterOptionsValidator : IValidateOptions<OpenRouterOptions>
{
    public ValidateOptionsResult Validate(string? name, OpenRouterOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            failures.Add(Required(nameof(OpenRouterOptions.ApiKey)));
        }

        if (string.IsNullOrWhiteSpace(options.EmbeddingModel))
        {
            failures.Add(Required(nameof(OpenRouterOptions.EmbeddingModel)));
        }

        if (string.IsNullOrWhiteSpace(options.ChatModel))
        {
            failures.Add(Required(nameof(OpenRouterOptions.ChatModel)));
        }

        if (options.BaseUrl is not { IsAbsoluteUri: true })
        {
            failures.Add($"The setting '{OpenRouterOptions.SectionName}:{nameof(OpenRouterOptions.BaseUrl)}' must be an absolute URL.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static string Required(string setting)
    {
        var key = $"{OpenRouterOptions.SectionName}:{setting}";
        return $"The setting '{key}' is required. Set it in configuration or as the environment variable '{key.Replace(":", "__", StringComparison.Ordinal)}'.";
    }
}
