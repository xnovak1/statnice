using Microsoft.Extensions.Options;

namespace Statnice.Application.Chat;

/// <summary>How many passages are retrieved for a question (section <c>Retrieval</c>).</summary>
public sealed class RetrievalOptions
{
    public const string SectionName = "Retrieval";

    /// <summary>The number of closest chunks put in the prompt.</summary>
    public int TopK { get; set; }
}

/// <summary>Fails startup with a message naming the invalid retrieval setting.</summary>
public sealed class RetrievalOptionsValidator : IValidateOptions<RetrievalOptions>
{
    /// <summary>More passages than this would crowd the model's context and cost too much per question.</summary>
    public const int MaxTopK = 50;

    public ValidateOptionsResult Validate(string? name, RetrievalOptions options) =>
        options.TopK is >= 1 and <= MaxTopK
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"The setting '{RetrievalOptions.SectionName}:{nameof(RetrievalOptions.TopK)}' must be between 1 and {MaxTopK}.");
}
