using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Statnice.Application.Captcha;
using Statnice.Application.Chat;
using Statnice.Application.Usage;
using Statnice.Domain.Usage;

namespace Statnice.Application.Quiz;

/// <summary>
/// Use case: anyone has their answer to a quiz question evaluated (L1). The passages are re-loaded by the chunk ids
/// the question came with, never taken from the browser; the question text is the browser's, so it is only data in
/// the prompt, like the answer. The chat model replies with structured output (a verdict and Markdown feedback),
/// whose <c>[n]</c> markers go through the <see cref="CitationFilter"/>. Nothing is stored or logged but the cost.
/// A visitor's request must carry a solved CAPTCHA challenge (L2), checked before the daily cap.
/// </summary>
public sealed partial class EvaluateQuizAnswerHandler(
    IQuizPassages quizPassages,
    IChatClient chatClient,
    HumanVerification humanVerification,
    DailyCostCap costCap,
    IOptions<QuizOptions> options,
    ILogger<EvaluateQuizAnswerHandler> logger)
{
    /// <summary>The longest answer accepted, in characters: as long as a question to the chat.</summary>
    public const int MaxAnswerLength = AskQuestionHandler.MaxQuestionLength;

    /// <summary>The longest quiz question accepted back from the browser, in characters.</summary>
    public const int MaxQuestionLength = 2000;

    /// <summary>The JSON schema of the model's reply.</summary>
    private static readonly JsonElement EvaluationSchema = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "verdict": { "type": "string", "enum": ["correct", "partial", "incorrect"] },
            "feedback": { "type": "string" }
          },
          "required": ["verdict", "feedback"],
          "additionalProperties": false
        }
        """).RootElement.Clone();

    private static readonly ChatOptions EvaluationOptions = new()
    {
        ResponseFormat = ChatResponseFormat.ForJsonSchema(
            EvaluationSchema, "quiz_evaluation", "The verdict on a student's answer and feedback on it."),
    };

    /// <summary>Why the answer is not evaluated at all, judging only by what was sent; <c>null</c> when it can be.</summary>
    public QuizRejection? Check(SubmittedQuizAnswer submitted)
    {
        ArgumentNullException.ThrowIfNull(submitted);
        if (string.IsNullOrWhiteSpace(submitted.Question) || submitted.Question.Length > MaxQuestionLength
            || submitted.ChunkIds is not { Count: > 0 } ids || ids.Count > options.Value.PassagesPerQuestion
            || ids.Distinct().Count() != ids.Count || ids.Contains(Guid.Empty))
        {
            return QuizRejection.InvalidQuiz;
        }

        return string.IsNullOrWhiteSpace(submitted.Answer) ? QuizRejection.EmptyAnswer
            : submitted.Answer.Length > MaxAnswerLength ? QuizRejection.AnswerTooLong
            : null;
    }

    /// <summary>
    /// Checks the answer and re-loads the question's passages, or says why it is rejected, before any AI call; a
    /// visitor's CAPTCHA solution is used up only when everything before it passed.
    /// </summary>
    public async Task<QuizPreparation> PrepareAsync(
        Requester requester, SubmittedQuizAnswer submitted, CancellationToken cancellationToken)
    {
        if (Check(submitted) is { } rejection)
        {
            return QuizPreparation.Rejected(rejection);
        }

        var ids = submitted.ChunkIds!;
        var found = await quizPassages.FindAsync([.. ids], cancellationToken);
        if (found.Count != ids.Count)
        {
            return QuizPreparation.Rejected(QuizRejection.SourcesGone);
        }

        if (!await humanVerification.PassesAsync(requester, cancellationToken))
        {
            return QuizPreparation.Rejected(QuizRejection.CaptchaFailed);
        }

        var spending = await costCap.CheckAsync(cancellationToken);
        if (spending.IsReached)
        {
            costCap.LogRefused(spending);
            return QuizPreparation.Rejected(QuizRejection.DailyCapReached);
        }

        // Numbered in the order the question was generated with, so [n] means the same passage both times.
        return QuizPreparation.Ready([.. ids.Select(id => found.Single(p => p.Chunk.Id == id))]);
    }

    /// <summary>
    /// Asks the model to evaluate an answer that <see cref="PrepareAsync"/> accepted against its passages; <c>null</c>
    /// when the provider failed or its reply was not a valid evaluation.
    /// </summary>
    public async Task<QuizEvaluation?> EvaluateAsync(
        SubmittedQuizAnswer submitted, IReadOnlyList<RetrievedPassage> passages, CancellationToken cancellationToken)
    {
        if (Check(submitted) is { } rejection)
        {
            throw new ArgumentException($"The answer was rejected: {rejection}.", nameof(submitted));
        }

        decimal? cost = null;
        string reply;
        try
        {
            var response = await chatClient.GetResponseAsync(
                PromptBuilder.BuildQuizEvaluation(submitted.Question!, submitted.Answer!, passages), EvaluationOptions, cancellationToken);
            cost = ProviderCost.Read(response.AdditionalProperties);
            reply = response.Text;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the exception's type: provider messages may echo the prompt back.
            LogProviderFailed(exception.GetType().FullName);
            return null;
        }
        finally
        {
            await costCap.RecordAsync(AiCallKind.QuizEvaluation, cost, CancellationToken.None);
        }

        if (Parse(reply) is not var (verdict, feedback))
        {
            LogInvalidReply();
            return null;
        }

        var filter = new CitationFilter(passages);
        var text = filter.Push(feedback) + filter.Flush();
        LogEvaluated(verdict, passages.Count, filter.Citations.Count);
        return new QuizEvaluation(verdict, text, filter.Citations);
    }

    /// <summary>The verdict and feedback of the model's JSON reply, or <c>null</c> when it is not one.</summary>
    private static (QuizVerdict Verdict, string Feedback)? Parse(string reply)
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("verdict", out var verdictElement) || verdictElement.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("feedback", out var feedbackElement) || feedbackElement.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            QuizVerdict? verdict = verdictElement.GetString() switch
            {
                "correct" => QuizVerdict.Correct,
                "partial" => QuizVerdict.Partial,
                "incorrect" => QuizVerdict.Incorrect,
                _ => null,
            };
            var feedback = feedbackElement.GetString()!.Trim();
            return verdict is { } v && feedback.Length > 0 ? (v, feedback) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(LogLevel.Information, "Evaluated a quiz answer as {Verdict} from {PassageCount} passages with {CitationCount} citations")]
    private partial void LogEvaluated(QuizVerdict verdict, int passageCount, int citationCount);

    [LoggerMessage(LogLevel.Error, "The AI provider failed while evaluating a quiz answer ({ExceptionType})")]
    private partial void LogProviderFailed(string? exceptionType);

    [LoggerMessage(LogLevel.Error, "The AI provider's evaluation of a quiz answer was not a valid JSON evaluation")]
    private partial void LogInvalidReply();
}

/// <summary>
/// An answer to a quiz question as the browser sent it: the question and its chunk ids as the quiz returned them,
/// and the visitor's answer. Nothing about it is trusted until <see cref="EvaluateQuizAnswerHandler.PrepareAsync"/>
/// has accepted it.
/// </summary>
public sealed record SubmittedQuizAnswer(string? Question, IReadOnlyList<Guid>? ChunkIds, string? Answer);

/// <summary>How well an answer covers what the passages say.</summary>
public enum QuizVerdict
{
    Correct,
    Partial,
    Incorrect,
}

/// <summary>The evaluation of an answer: the verdict, Markdown feedback with <c>[n]</c> markers, and their citations.</summary>
public sealed record QuizEvaluation(QuizVerdict Verdict, string Feedback, IReadOnlyList<Citation> Citations);
