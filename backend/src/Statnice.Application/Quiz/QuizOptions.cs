using Microsoft.Extensions.Options;

namespace Statnice.Application.Quiz;

/// <summary>How quiz questions are built (section <c>Quiz</c>, L1).</summary>
public sealed class QuizOptions
{
    public const string SectionName = "Quiz";

    /// <summary>The most consecutive chunks a quiz question is generated from, and its answer evaluated against.</summary>
    public int PassagesPerQuestion { get; set; } = 3;
}

/// <summary>Fails startup with a message naming the invalid quiz setting.</summary>
public sealed class QuizOptionsValidator : IValidateOptions<QuizOptions>
{
    /// <summary>More passages than this make a question too broad to answer briefly.</summary>
    public const int MaxPassagesPerQuestion = 10;

    public ValidateOptionsResult Validate(string? name, QuizOptions options) =>
        options.PassagesPerQuestion is >= 1 and <= MaxPassagesPerQuestion
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"The setting '{QuizOptions.SectionName}:{nameof(QuizOptions.PassagesPerQuestion)}' must be between 1 and {MaxPassagesPerQuestion}.");
}
